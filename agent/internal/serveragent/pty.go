package serveragent

import (
	"strings"
	"sync"
	"sync/atomic"
	"time"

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
	key     string
	bulk    *bulkSession
	stream  *bulkStream
	process terminalProcess
	input   chan []byte
	done    chan struct{}
	dropped atomic.Uint32
}

const maxTerminalSessions = 8

func (s *controlSession) openTerminal(request *agentv1.TerminalOpen) {
	key := request.SessionId

	if !terminalAvailable() {
		s.closeTerminalWith(key, -1, "当前环境不支持 PTY/ConPTY")
		return
	}

	if s.state.isReadOnly() {
		s.closeTerminalWith(key, -1, "服务器处于只读模式，禁止打开终端。")
		return
	}

	if !s.state.terminalAllowed() {
		s.closeTerminalWith(key, -1, "服务器未开启终端能力。")
		return
	}

	bulk := s.currentBulk()
	if bulk == nil {
		s.closeTerminalWith(key, -1, "bulk_unavailable")
		return
	}

	s.terminalsMu.Lock()
	active := len(s.terminals)
	s.terminalsMu.Unlock()

	if active >= maxTerminalSessions {
		s.closeTerminalWith(key, -1, "终端会话数已达到代理上限。")
		return
	}

	cols, rows := normalizeTerminalSize(int(request.Cols), int(request.Rows))

	var process terminalProcess
	var err error

	if request.ContainerId != "" {
		process, err = s.startContainerTerminal(request, cols, rows)
	} else {
		process, err = startTerminal(resolveShell(request.Shell), cols, rows)
	}
	if err != nil {
		s.closeTerminalWith(key, -1, err.Error())
		return
	}

	session := &terminalSession{
		key:     key,
		bulk:    bulk,
		process: process,
		input:   make(chan []byte, 64),
		done:    make(chan struct{}),
	}

	// 检查与插入必须同一把锁：并发打开不会超过上限；同 ID 重复打开先关闭旧会话。
	s.terminalsMu.Lock()
	if len(s.terminals) >= maxTerminalSessions {
		s.terminalsMu.Unlock()
		_ = process.Close()
		s.closeTerminalWith(key, -1, "终端会话数已达到代理上限。")
		return
	}

	previous := s.terminals[key]
	session.stream = bulk.ensureStream(key, bulkStreamTerminal)
	s.terminals[key] = session
	s.terminalsMu.Unlock()

	if previous != nil {
		_ = previous.process.Close()
	}

	// 插入期间配置可能刚好收紧，重新校验避免新会话逃过状态变更清理。
	if s.state.isReadOnly() || !s.state.terminalAllowed() {
		owned := false
		s.terminalsMu.Lock()
		if s.terminals[key] == session {
			delete(s.terminals, key)
			owned = true
		}
		s.terminalsMu.Unlock()
		if owned {
			session.bulk.removeStreamState(key, session.stream)
			s.closeTerminalWith(key, -1, "server_state_changed")
		}
		_ = process.Close()
		return
	}

	// 控制流的 TerminalOpen 可能晚于首块 bulk 输入到达，这里按序补投。
	for _, pending := range s.takePendingTerminal(key) {
		select {
		case session.input <- pending:
		default:
			bulk.grantInbound(key, int64(len(pending)))
		}
	}

	go s.writeLoop(session, session.done)
	go s.pumpTerminal(key, session)
}

func normalizeTerminalSize(cols, rows int) (int, int) {
	if cols < 20 || cols > 500 {
		cols = 120
	}

	if rows < 5 || rows > 200 {
		rows = 32
	}

	return cols, rows
}

func (s *controlSession) writeLoop(t *terminalSession, sessionDone <-chan struct{}) {
	for {
		select {
		case <-sessionDone:
			return
		case <-s.ctx.Done():
			return
		case data := <-t.input:
			if len(data) == 0 {
				continue
			}

			if s.state.isReadOnly() || !s.state.terminalAllowed() {
				_ = t.process.Close()
				return
			}

			if _, err := t.process.Write(data); err != nil {
				return
			}

			// PTY 真正写完后补授信用，避免面板把未消费的输入算作已消费。
			if t.bulk != nil {
				t.bulk.grantInbound(t.key, int64(len(data)))
			}
		}
	}
}

func (s *controlSession) pumpTerminal(key string, session *terminalSession) {
	defer close(session.done)
	defer session.process.Close()

	buffer := make([]byte, 32*1024)

	for {
		read, err := session.process.Read(buffer)
		if read > 0 {
			if writeErr := session.bulk.writeData(
				s.ctx,
				key,
				bulkStreamTerminal,
				buffer[:read],
				0,
			); writeErr != nil {
				// 数据通道断开时主动结束 PTY，避免 Wait 永久阻塞。
				_ = session.process.Close()
				break
			}
		}

		if err != nil {
			break
		}
	}

	code, _ := session.process.Wait()
	owned := false
	s.terminalsMu.Lock()
	if current, ok := s.terminals[key]; ok && current == session {
		delete(s.terminals, key)
		owned = true
	}
	s.terminalsMu.Unlock()

	if owned {
		session.bulk.removeStreamState(key, session.stream)
		s.closeTerminalWith(key, int32(code), "agent_closed")
	}
}

func (s *controlSession) closeTerminalWith(key string, code int32, reason string) {
	s.clearPendingTerminal(key)
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_TerminalClosed{TerminalClosed: &agentv1.TerminalClosed{
			SessionId: key,
			ExitCode:  code,
			Reason:    reason,
		}},
	})
}

func (s *controlSession) terminalInput(request *agentv1.TerminalInput) {
	s.injectTerminalInput(request.SessionId, request.Data)
}

func (s *controlSession) handleTerminalBulkInput(key string, data []byte) {
	s.injectTerminalInput(key, data)
}

func (s *controlSession) injectTerminalInput(key string, data []byte) {
	if s.state.isReadOnly() || !s.state.terminalAllowed() {
		if session := s.lookupTerminal(key); session != nil {
			_ = session.process.Close()
		}
		return
	}

	session := s.lookupTerminal(key)
	if session == nil {
		// TerminalOpen 可能仍在控制流队列中；先缓存，待会话建立后补投。
		s.bufferTerminalInput(key, data)
		return
	}

	// 交互输入的时效性高于完整性：队列满时丢弃，而不是阻塞数据通道。
	select {
	case session.input <- data:
	default:
		count := session.dropped.Add(1)
		if count%100 == 0 {
			s.tryEnqueue(&agentv1.AgentMessage{
				Payload: &agentv1.AgentMessage_TerminalInputDropped{
					TerminalInputDropped: &agentv1.TerminalInputDropped{
						SessionId: key,
						Count:     count,
					},
				},
			})
		}

		// 丢弃的输入不会再被消费，立即归还信用，避免面板输入窗口被永久占用。
		session.bulk.grantInbound(key, int64(len(data)))
	}
}

const pendingTerminalLimit = 64

func (s *controlSession) bufferTerminalInput(key string, data []byte) {
	dropped := false

	s.pendingTerminalMu.Lock()
	items := s.pendingTerminal[key]

	if len(items) >= pendingTerminalLimit {
		dropped = true
	} else {
		s.pendingTerminal[key] = append(items, data)
	}
	s.pendingTerminalMu.Unlock()

	if dropped {
		if bulk := s.currentBulk(); bulk != nil {
			bulk.grantInbound(key, int64(len(data)))
		}
	}
}

func (s *controlSession) takePendingTerminal(key string) [][]byte {
	s.pendingTerminalMu.Lock()
	defer s.pendingTerminalMu.Unlock()

	items := s.pendingTerminal[key]
	delete(s.pendingTerminal, key)
	return items
}

func (s *controlSession) clearPendingTerminal(key string) {
	s.pendingTerminalMu.Lock()
	delete(s.pendingTerminal, key)
	s.pendingTerminalMu.Unlock()
}

func (s *controlSession) closeTerminalsWithBulk(bulk *bulkSession, reason string) {
	s.terminalsMu.Lock()

	var sessions []*terminalSession

	for key, session := range s.terminals {
		if session.bulk == bulk {
			delete(s.terminals, key)
			sessions = append(sessions, session)
		}
	}

	s.terminalsMu.Unlock()

	for _, session := range sessions {
		_ = session.process.Close()
		bulk.removeStreamState(session.key, session.stream)
		s.clearPendingTerminal(session.key)
		s.closeTerminalWith(session.key, -1, reason)
	}
}

func (s *controlSession) terminalResize(request *agentv1.TerminalResize) {
	session := s.lookupTerminal(request.SessionId)
	if session == nil {
		return
	}

	cols, rows := normalizeTerminalSize(int(request.Cols), int(request.Rows))
	_ = session.process.Resize(cols, rows)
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

	s.pendingTerminalMu.Lock()
	clear(s.pendingTerminal)
	s.pendingTerminalMu.Unlock()

	for _, session := range sessions {
		_ = session.process.Close()
	}

	if len(sessions) == 0 {
		return
	}

	// 并行等待所有读协程退出，最多等 3 秒，避免逐个阻塞拖慢退出。
	done := make(chan struct{})
	var wg sync.WaitGroup
	wg.Add(len(sessions))

	for _, session := range sessions {
		go func(session *terminalSession) {
			defer wg.Done()
			<-session.done
		}(session)
	}

	go func() {
		wg.Wait()
		close(done)
	}()

	select {
	case <-done:
	case <-time.After(3 * time.Second):
	}
}

// closeTerminalsForStateChange 在配置收紧（只读/禁用终端/停用）时非阻塞地关闭全部终端。
func (s *controlSession) closeTerminalsForStateChange(reason string) {
	s.terminalsMu.Lock()
	sessions := make([]*terminalSession, 0, len(s.terminals))
	for key, session := range s.terminals {
		delete(s.terminals, key)
		sessions = append(sessions, session)
	}
	s.terminalsMu.Unlock()

	if len(sessions) == 0 {
		return
	}

	s.pendingTerminalMu.Lock()
	clear(s.pendingTerminal)
	s.pendingTerminalMu.Unlock()

	for _, session := range sessions {
		if session.bulk != nil {
			session.bulk.removeStreamState(session.key, session.stream)
		}
		s.closeTerminalWith(session.key, -1, reason)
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
