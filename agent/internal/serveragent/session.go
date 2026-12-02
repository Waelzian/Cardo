package serveragent

import (
	"context"
	"errors"
	"fmt"
	"io"
	"runtime"
	"strings"
	"sync"
	"time"

	"cardo-agent/internal/agent"
	"cardo-agent/internal/config"
	agentv1 "cardo-agent/internal/proto/agentv1"
)

const inventoryInterval = 30 * time.Second

// controlLoop 建立并维持 Session 双向流；任一端断开都返回，由外层按退避重连。
func (r *Runner) controlLoop(ctx context.Context, client agentv1.AgentControlClient) error {
	stream, err := client.Session(ctx)
	if err != nil {
		return fmt.Errorf("建立会话流失败: %w", err)
	}

	runCtx, cancel := context.WithCancel(ctx)
	defer cancel()

	session := &controlSession{
		cfg:       r.cfg,
		ctx:       runCtx,
		out:       make(chan *agentv1.AgentMessage, 256),
		stop:      cancel,
		terminals: make(map[string]*terminalSession),
		uploads:   make(map[string]*uploadState),
		rejected:  make(map[string]string),
	}
	defer session.closeAllTerminals()
	defer session.closeAllUploads()

	session.enqueue(&agentv1.AgentMessage{
		ServerId: r.cfg.ServerID,
		Payload: &agentv1.AgentMessage_Hello{Hello: &agentv1.SessionHello{
			AgentVersion: agent.Version,
			Os:           runtime.GOOS,
			Arch:         runtime.GOARCH,
			Capabilities: []string{
				"session-control", "inventory", "terminal", "files",
			},
		}},
	})

	sendErr := make(chan error, 1)
	go func() { sendErr <- session.sendLoop(stream) }()
	go session.inventoryLoop()

	for {
		message, err := stream.Recv()
		if err != nil {
			cancel()

			select {
			case failure := <-sendErr:
				if failure != nil && !errors.Is(failure, context.Canceled) && ctx.Err() == nil {
					return failure
				}
			default:
			}

			if ctx.Err() != nil {
				return ctx.Err()
			}

			return fmt.Errorf("会话流中断: %w", err)
		}

		session.dispatch(message)
	}
}

type sessionState struct {
	mu              sync.RWMutex
	readOnly        bool
	filesEnabled    bool
	terminalEnabled bool
}

func (s *sessionState) set(readOnly, filesEnabled, terminalEnabled bool) {
	s.mu.Lock()
	defer s.mu.Unlock()

	s.readOnly = readOnly
	s.filesEnabled = filesEnabled
	s.terminalEnabled = terminalEnabled
}

func (s *sessionState) isReadOnly() bool {
	s.mu.RLock()
	defer s.mu.RUnlock()
	return s.readOnly
}

func (s *sessionState) filesAllowed() bool {
	s.mu.RLock()
	defer s.mu.RUnlock()
	return s.filesEnabled
}

func (s *sessionState) terminalAllowed() bool {
	s.mu.RLock()
	defer s.mu.RUnlock()
	return s.terminalEnabled
}

// controlSession 持有一次 Session 流的出站队列与终端/上传状态。
type controlSession struct {
	cfg  *config.Config
	ctx  context.Context
	out  chan *agentv1.AgentMessage
	stop context.CancelFunc

	state sessionState

	terminalsMu sync.Mutex
	terminals   map[string]*terminalSession

	uploadsMu sync.Mutex
	uploads   map[string]*uploadState
	uploadsWG sync.WaitGroup

	rejectedMu sync.Mutex
	rejected   map[string]string
}

func (s *controlSession) enqueue(message *agentv1.AgentMessage) {
	select {
	case s.out <- message:
	case <-s.ctx.Done():
	}
}

func (s *controlSession) sendLoop(stream agentv1.AgentControl_SessionClient) error {
	for {
		select {
		case <-s.ctx.Done():
			return s.ctx.Err()
		case message := <-s.out:
			if err := stream.Send(message); err != nil {
				s.stop()
				return err
			}
		}
	}
}

func (s *controlSession) inventoryLoop() {
	s.pushInventory("")

	ticker := time.NewTicker(inventoryInterval)
	defer ticker.Stop()

	for {
		select {
		case <-s.ctx.Done():
			return
		case <-ticker.C:
			s.pushInventory("")
		}
	}
}

func (s *controlSession) pushInventory(requestID string) {
	snapshot := collectInventory(s.ctx)
	snapshot.RequestId = requestID

	s.enqueue(&agentv1.AgentMessage{
		ServerId: s.cfg.ServerID,
		Payload:  &agentv1.AgentMessage_Inventory{Inventory: snapshot},
	})
}

func (s *controlSession) dispatch(message *agentv1.ServerMessage) {
	switch payload := message.Payload.(type) {
	case *agentv1.ServerMessage_Ack:
		s.state.set(payload.Ack.ReadOnly, payload.Ack.FilesEnabled, payload.Ack.TerminalEnabled)

	case *agentv1.ServerMessage_RefreshInventory:
		requestID := payload.RefreshInventory.RequestId
		go s.pushInventory(requestID)

	case *agentv1.ServerMessage_ExecuteCommand:
		go s.executeCommand(payload.ExecuteCommand)

	case *agentv1.ServerMessage_FetchContainerLogs:
		go s.sendContainerLogs(payload.FetchContainerLogs)

	case *agentv1.ServerMessage_TerminalOpen:
		go s.openTerminal(payload.TerminalOpen)

	case *agentv1.ServerMessage_TerminalInput:
		s.terminalInput(payload.TerminalInput)

	case *agentv1.ServerMessage_TerminalResize:
		s.terminalResize(payload.TerminalResize)

	case *agentv1.ServerMessage_TerminalClose:
		s.closeTerminal(payload.TerminalClose)

	case *agentv1.ServerMessage_FileListRequest:
		go s.handleFileList(s.ctx, payload.FileListRequest)

	case *agentv1.ServerMessage_FileDownloadRequest:
		go s.handleFileDownload(payload.FileDownloadRequest)

	case *agentv1.ServerMessage_FileUploadChunk:
		s.handleFileUpload(payload.FileUploadChunk)

	case *agentv1.ServerMessage_FileOpRequest:
		go s.handleFileOp(payload.FileOpRequest)
	}
}

func (s *controlSession) executeCommand(command *agentv1.ExecuteCommand) {
	result := &agentv1.CommandResult{
		CommandId:       command.CommandId,
		CompletedAtUnix: time.Now().Unix(),
	}

	action, operation, valid := parseAction(command.Action)
	if !valid {
		result.Error = "动作不在白名单内"
		s.enqueueCommandResult(result)
		return
	}

	if action != actionSyncInventory && s.state.isReadOnly() {
		result.Error = "服务器处于只读模式，禁止执行控制动作"
		s.enqueueCommandResult(result)
		return
	}

	ctx, cancel := context.WithTimeout(s.ctx, 60*time.Second)
	defer cancel()

	var output string
	var err error

	switch {
	case action == actionSyncInventory:
		go s.pushInventory("")
		output = "库存刷新已排队"

	case strings.HasPrefix(action, "service."):
		output, err = controlService(ctx, operation, command.Target)

	case strings.HasPrefix(action, "container."):
		output, err = containerAction(ctx, operation, command.Target)

	default:
		err = fmt.Errorf("不支持的动作: %s", action)
	}

	result.Output = output
	if err != nil {
		result.Error = err.Error()
	} else {
		result.Success = true
	}

	s.enqueueCommandResult(result)
}

func (s *controlSession) enqueueCommandResult(result *agentv1.CommandResult) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_CommandResult{CommandResult: result},
	})
}

func (s *controlSession) sendContainerLogs(request *agentv1.FetchContainerLogs) {
	reader, err := startContainerLogs(s.ctx, request.ContainerId, int(request.TailLines))
	if err != nil {
		s.enqueueContainerLogs(request.RequestId, request.ContainerId, "", true, err.Error())
		return
	}
	defer reader.Close()

	const chunkSize = 32 * 1024
	buffer := make([]byte, chunkSize)
	sent := false

	for {
		read, readErr := reader.Read(buffer)
		if read > 0 {
			sent = true
			s.enqueueContainerLogs(request.RequestId, request.ContainerId, string(buffer[:read]), false, "")
		}

		if readErr != nil {
			// 非零退出在已有输出时按正常结束处理，仅把错误附在最后一帧。
			failure := ""
			if readErr != io.EOF && !sent {
				failure = readErr.Error()
			}

			s.enqueueContainerLogs(request.RequestId, request.ContainerId, "", true, failure)
			return
		}
	}
}

func (s *controlSession) enqueueContainerLogs(requestID, containerID, data string, eof bool, failure string) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_ContainerLogs{ContainerLogs: &agentv1.ContainerLogsChunk{
			RequestId:   requestID,
			ContainerId: containerID,
			Data:        data,
			Eof:         eof,
			Error:       failure,
		}},
	})
}
