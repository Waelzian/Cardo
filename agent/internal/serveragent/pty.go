package serveragent

import (
	"strings"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

// terminalProcess 是跨平台 PTY 的最小抽象。
type terminalProcess interface {
	Read(p []byte) (int, error)
	Write(p []byte) (int, error)
	Resize(cols, rows int) error
	Close() error
	Wait() (int, error)
}

// terminalSession 为每个终端提供独立的有界输入队列与单写协程，
// 避免 PTY 缓冲写满时阻塞整条控制流的接收循环。
type terminalSession struct {
	process terminalProcess
	input   chan []byte
}

const maxTerminalSessions = 8

func (s *controlSession) openTerminal(request *agentv1.TerminalOpen) {
	key := request.SessionId

	if s.state.isReadOnly() {
		s.closeTerminalWith(key, -1, "服务器处于只读模式，禁止打开终端。")
		return
	}

	if !s.state.terminalAllowed() {
		s.closeTerminalWith(key, -1, "服务器未开启终端能力。")
		return
	}

	s.terminalsMu.Lock()
	active := len(s.terminals)
	s.terminalsMu.Unlock()

	if active >= maxTerminalSessions {
		s.closeTerminalWith(key, -1, "终端会话数已达到代理上限。")
		return
	}

	process, err := startTerminal(resolveShell(request.Shell), int(request.Cols), int(request.Rows))
	if err != nil {
		s.closeTerminalWith(key, -1, err.Error())
		return
	}

	session := &terminalSession{
		process: process,
		input:   make(chan []byte, 64),
	}

	s.terminalsMu.Lock()
	s.terminals[key] = session
	s.terminalsMu.Unlock()

	go session.writeLoop(s.ctx.Done())
	go s.pumpTerminal(key, session)
}

func (t *terminalSession) writeLoop(done <-chan struct{}) {
	for {
		select {
		case <-done:
			return
		case data := <-t.input:
			if _, err := t.process.Write(data); err != nil {
				return
			}
		}
	}
}

func (s *controlSession) pumpTerminal(key string, session *terminalSession) {
	defer session.process.Close()

	buffer := make([]byte, 32*1024)

	for {
		read, err := session.process.Read(buffer)
		if read > 0 {
			s.enqueue(&agentv1.AgentMessage{
				Payload: &agentv1.AgentMessage_TerminalOutput{TerminalOutput: &agentv1.TerminalOutput{
					SessionId: key,
					Data:      append([]byte(nil), buffer[:read]...),
				}},
			})
		}

		if err != nil {
			break
		}
	}

	code, _ := session.process.Wait()
	s.terminalsMu.Lock()
	delete(s.terminals, key)
	s.terminalsMu.Unlock()

	s.closeTerminalWith(key, int32(code), "会话已结束。")
}

func (s *controlSession) closeTerminalWith(key string, code int32, reason string) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_TerminalClosed{TerminalClosed: &agentv1.TerminalClosed{
			SessionId: key,
			ExitCode:  code,
			Reason:    reason,
		}},
	})
}

func (s *controlSession) terminalInput(request *agentv1.TerminalInput) {
	session := s.lookupTerminal(request.SessionId)
	if session == nil {
		return
	}

	// 交互输入的时效性高于完整性：队列满时丢弃，而不是阻塞控制流。
	select {
	case session.input <- request.Data:
	default:
	}
}

func (s *controlSession) terminalResize(request *agentv1.TerminalResize) {
	session := s.lookupTerminal(request.SessionId)
	if session == nil {
		return
	}

	_ = session.process.Resize(int(request.Cols), int(request.Rows))
}

func (s *controlSession) closeTerminal(request *agentv1.TerminalClose) {
	session := s.lookupTerminal(request.SessionId)
	if session == nil {
		return
	}

	_ = session.process.Close()
}

func (s *controlSession) lookupTerminal(key string) *terminalSession {
	s.terminalsMu.Lock()
	defer s.terminalsMu.Unlock()
	return s.terminals[key]
}

func (s *controlSession) closeAllTerminals() {
	s.terminalsMu.Lock()
	sessions := make([]*terminalSession, 0, len(s.terminals))
	for key, session := range s.terminals {
		sessions = append(sessions, session)
		delete(s.terminals, key)
	}
	s.terminalsMu.Unlock()

	for _, session := range sessions {
		_ = session.process.Close()
	}
}

// resolveShell 只接受内置白名单，未知值回落到 auto。
func resolveShell(shell string) string {
	value := strings.ToLower(strings.TrimSpace(shell))

	switch value {
	case "auto", "":
		return platformDefaultShell()
	case "bash", "sh", "zsh", "fish", "pwsh", "powershell", "cmd":
		return platformShell(value)
	default:
		return platformDefaultShell()
	}
}
