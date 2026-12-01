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

func (s *controlSession) openTerminal(request *agentv1.TerminalOpen) {
	key := request.SessionId

	if s.state.isReadOnly() {
		s.closeTerminalWith(key, -1, "服务器处于只读模式，禁止打开终端。")
		return
	}

	process, err := startTerminal(resolveShell(request.Shell), int(request.Cols), int(request.Rows))
	if err != nil {
		s.closeTerminalWith(key, -1, err.Error())
		return
	}

	s.terminalsMu.Lock()
	s.terminals[key] = process
	s.terminalsMu.Unlock()

	go s.pumpTerminal(key, process)
}

func (s *controlSession) pumpTerminal(key string, process terminalProcess) {
	defer process.Close()

	buffer := make([]byte, 32*1024)

	for {
		read, err := process.Read(buffer)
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

	code, _ := process.Wait()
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
	process := s.lookupTerminal(request.SessionId)
	if process == nil {
		return
	}

	_, _ = process.Write(request.Data)
}

func (s *controlSession) terminalResize(request *agentv1.TerminalResize) {
	process := s.lookupTerminal(request.SessionId)
	if process == nil {
		return
	}

	_ = process.Resize(int(request.Cols), int(request.Rows))
}

func (s *controlSession) closeTerminal(request *agentv1.TerminalClose) {
	process := s.lookupTerminal(request.SessionId)
	if process == nil {
		return
	}

	_ = process.Close()
}

func (s *controlSession) lookupTerminal(key string) terminalProcess {
	s.terminalsMu.Lock()
	defer s.terminalsMu.Unlock()
	return s.terminals[key]
}

func (s *controlSession) closeAllTerminals() {
	s.terminalsMu.Lock()
	processes := make([]terminalProcess, 0, len(s.terminals))
	for key, process := range s.terminals {
		processes = append(processes, process)
		delete(s.terminals, key)
	}
	s.terminalsMu.Unlock()

	for _, process := range processes {
		_ = process.Close()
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
