package serveragent

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"fmt"
	"io"
	"log"
	"runtime"
	"strings"
	"sync"
	"time"

	"cardo-agent/internal/agent"
	"cardo-agent/internal/config"
	agentv1 "cardo-agent/internal/proto/agentv1"
)

const inventoryInterval = 30 * time.Second

// errTerminated 表示面板已要求代理下线；外层应停止重连。
var errTerminated = errors.New("agent terminated by panel")

// controlLoop 建立并维持 Session 双向流；任一端断开都返回，由外层按退避重连。
func (r *Runner) controlLoop(
	ctx context.Context,
	client agentv1.AgentControlClient,
	runtimeState *telemetryRuntime,
) error {
	stream, err := client.Session(ctx)
	if err != nil {
		return fmt.Errorf("建立会话流失败: %w", err)
	}

	runCtx, cancel := context.WithCancel(ctx)
	defer cancel()

	session := &controlSession{
		cfg:                r.cfg,
		dataDir:            r.dataDir,
		runner:             r,
		ctx:                runCtx,
		runtime:            runtimeState,
		ready:              make(chan struct{}),
		capabilityRevision: uint64(time.Now().UnixMilli()),
		outControl:         make(chan *agentv1.AgentMessage, 64),
		outTerminal:        make(chan *agentv1.AgentMessage, 64),
		outFile:            make(chan *agentv1.AgentMessage, 32),
		outLogs:            make(chan *agentv1.AgentMessage, 32),
		outInventory:       make(chan *agentv1.AgentMessage, 4),
		stop:               cancel,
		terminals:          make(map[string]*terminalSession),
		uploads:            make(map[string]*uploadState),
		pendingUploads:     make(map[string][]uploadItem),
		pendingTerminal:    make(map[string][][]byte),
		rejected:           make(map[string]string),
		state:              sessionState{readOnly: true}, // Ack 前一律按只读处理，避免 fail-open。
		commandCache:       make(map[string]cachedCommand),
		commandSlots:       make(chan struct{}, commandConcurrency),
		cancels:            make(map[string]context.CancelFunc),
		downloadSlots:      make(chan struct{}, 2),
		listSlots:          make(chan struct{}, 4),
		logSlots:           make(chan struct{}, 2),
		uploadSlots:        make(chan struct{}, 2),
	}
	defer session.closeAllTerminals()
	defer session.closeAllUploads()

	dockerAvailable, _, _, _ := r.dockerFacts(runCtx)
	statuses := collectCapabilityStatuses(runCtx, dockerAvailable)
	caps := availableCapabilities(statuses)
	capabilityReport := buildCapabilityReport(statuses, session.capabilityRevision, time.Now())
	session.capabilityHash, _ = capabilityReportFingerprint(capabilityReport)

	session.enqueue(&agentv1.AgentMessage{
		ServerId:   r.cfg.ServerID,
		SentAtUnix: time.Now().Unix(),
		Payload: &agentv1.AgentMessage_Hello{Hello: &agentv1.SessionHello{
			AgentVersion:     agent.Version,
			Os:               runtime.GOOS,
			Arch:             runtime.GOARCH,
			ProtocolVersion:  4,
			SentAtUnix:       time.Now().Unix(),
			Roles:            []string{"server"},
			Capabilities:     caps,
			AgentInstanceId:  r.instanceID,
			CapabilityReport: capabilityReport,
		}},
	})

	sendErr := make(chan error, 1)
	go func() { sendErr <- session.sendLoop(stream) }()
	go session.heartbeatLoop()
	go session.capabilitiesLoop()
	go session.inventoryLoop()
	go r.bulkLoop(runCtx, client, session)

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

		if session.dispatch(message) {
			r.terminated.Store(true)
			cancel()
			return errTerminated
		}
	}
}

type sessionState struct {
	mu              sync.RWMutex
	readOnly        bool
	filesEnabled    bool
	terminalEnabled bool
	configVersion   uint64
	updatePublicKey string
	updating        bool
}

func (s *sessionState) set(readOnly, filesEnabled, terminalEnabled bool, configVersion uint64) bool {
	s.mu.Lock()
	defer s.mu.Unlock()

	if configVersion > 0 && configVersion <= s.configVersion {
		return false
	}

	s.readOnly = readOnly
	s.filesEnabled = filesEnabled
	s.terminalEnabled = terminalEnabled
	if configVersion > s.configVersion {
		s.configVersion = configVersion
	}
	return true
}

func (s *sessionState) setUpdatePublicKey(value string) {
	if value == "" {
		return
	}
	s.mu.Lock()
	s.updatePublicKey = value
	s.mu.Unlock()
}

func (s *sessionState) beginUpdate() bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.updating {
		return false
	}
	s.updating = true
	return true
}

func (s *sessionState) finishUpdate() {
	s.mu.Lock()
	s.updating = false
	s.mu.Unlock()
}

func (s *sessionState) publicKey() string {
	s.mu.RLock()
	defer s.mu.RUnlock()
	return s.updatePublicKey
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

func (s *sessionState) currentVersion() uint64 {
	s.mu.RLock()
	defer s.mu.RUnlock()
	return s.configVersion
}

func (s *controlSession) attachBulk(bulk *bulkSession) {
	s.bulkMu.Lock()
	s.bulk = bulk
	s.bulkMu.Unlock()
}

func (s *controlSession) detachBulk(bulk *bulkSession) {
	s.bulkMu.Lock()
	if s.bulk == bulk {
		s.bulk = nil
	}
	s.bulkMu.Unlock()

	s.abortUploadsWithBulk(bulk)
	s.closeTerminalsWithBulk(bulk, "bulk_disconnected")
}

func (s *controlSession) currentBulk() *bulkSession {
	s.bulkMu.Lock()
	defer s.bulkMu.Unlock()
	return s.bulk
}

// controlSession 持有一次 Session 流的出站队列与终端/上传状态。
type controlSession struct {
	cfg     *config.Config
	dataDir string
	ctx     context.Context
	stop    context.CancelFunc
	runner  *Runner
	runtime *telemetryRuntime

	ready             chan struct{}
	readyOnce         sync.Once
	metaMu            sync.Mutex
	sessionID         string
	heartbeatInterval time.Duration
	heartbeatSeq      uint64

	capMu              sync.Mutex
	capabilityRevision uint64
	capabilityHash     string

	// 出站按类别隔离：控制消息优先，文件/日志/库存满载不阻塞命令与心跳。
	outControl   chan *agentv1.AgentMessage
	outTerminal  chan *agentv1.AgentMessage
	outFile      chan *agentv1.AgentMessage
	outLogs      chan *agentv1.AgentMessage
	outInventory chan *agentv1.AgentMessage

	state sessionState

	bulkMu sync.Mutex
	bulk   *bulkSession

	terminalsMu sync.Mutex
	terminals   map[string]*terminalSession

	uploadsMu      sync.Mutex
	uploads        map[string]*uploadState
	pendingMut     sync.Mutex
	pendingUploads map[string][]uploadItem
	uploadsWG      sync.WaitGroup

	pendingTerminalMu sync.Mutex
	pendingTerminal   map[string][][]byte

	rejectedMu sync.Mutex
	rejected   map[string]string

	inventoryMu      sync.Mutex
	inventoryRunning bool
	inventoryWaiters []string

	commandMu    sync.Mutex
	commandCache map[string]cachedCommand
	commandSlots chan struct{}

	cancelMu sync.Mutex
	cancels  map[string]context.CancelFunc

	downloadSlots chan struct{}
	listSlots     chan struct{}
	logSlots      chan struct{}
	uploadSlots   chan struct{}
}

type cachedCommand struct {
	result *agentv1.CommandResult
	at     time.Time
}

func (s *controlSession) enqueue(message *agentv1.AgentMessage) {
	channel := s.outboundChannel(message)

	select {
	case channel <- message:
	case <-s.ctx.Done():
	}
}

// tryEnqueue 用于背压反馈：队列满时直接丢弃，不能反过来阻塞接收循环。
func (s *controlSession) tryEnqueue(message *agentv1.AgentMessage) {
	channel := s.outboundChannel(message)

	select {
	case channel <- message:
	case <-s.ctx.Done():
	default:
	}
}

func (s *controlSession) outboundChannel(message *agentv1.AgentMessage) chan *agentv1.AgentMessage {
	switch message.Payload.(type) {
	case *agentv1.AgentMessage_Inventory:
		return s.outInventory
	case *agentv1.AgentMessage_TerminalOutput,
		*agentv1.AgentMessage_TerminalClosed,
		*agentv1.AgentMessage_TerminalInputDropped:
		return s.outTerminal
	case *agentv1.AgentMessage_FileChunk:
		return s.outFile
	case *agentv1.AgentMessage_ContainerLogs:
		return s.outLogs
	default:
		return s.outControl
	}
}

func (s *controlSession) sendLoop(stream agentv1.AgentControl_SessionClient) error {
	for {
		// 控制消息优先发送：文件/日志洪峰不能拖慢命令结果与关闭通知。
		select {
		case <-s.ctx.Done():
			return s.ctx.Err()
		case message := <-s.outControl:
			if err := s.send(stream, message); err != nil {
				return err
			}
			continue
		default:
		}

		select {
		case <-s.ctx.Done():
			return s.ctx.Err()
		case message := <-s.outControl:
			if err := s.send(stream, message); err != nil {
				return err
			}
		case message := <-s.outTerminal:
			if err := s.send(stream, message); err != nil {
				return err
			}
		case message := <-s.outFile:
			if err := s.send(stream, message); err != nil {
				return err
			}
		case message := <-s.outLogs:
			if err := s.send(stream, message); err != nil {
				return err
			}
		case message := <-s.outInventory:
			if err := s.send(stream, message); err != nil {
				return err
			}
		}
	}
}

func (s *controlSession) send(stream agentv1.AgentControl_SessionClient, message *agentv1.AgentMessage) error {
	if err := stream.Send(message); err != nil {
		s.stop()
		return err
	}

	return nil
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
	// singleflight：刷新请求与 30s 定时器共用同一次采集，等待者复用结果。
	s.inventoryMu.Lock()
	if s.inventoryRunning {
		if requestID != "" {
			s.inventoryWaiters = append(s.inventoryWaiters, requestID)
		}
		s.inventoryMu.Unlock()
		return
	}
	s.inventoryRunning = true
	s.inventoryMu.Unlock()

	ctx, cancel := context.WithTimeout(s.ctx, 15*time.Second)
	snapshot := s.runner.collectInventory(ctx)
	cancel()
	snapshot.RequestId = requestID

	s.enqueue(&agentv1.AgentMessage{
		ServerId: s.cfg.ServerID,
		Payload:  &agentv1.AgentMessage_Inventory{Inventory: snapshot},
	})

	s.inventoryMu.Lock()
	waiters := s.inventoryWaiters
	s.inventoryWaiters = nil
	s.inventoryRunning = false
	s.inventoryMu.Unlock()

	for _, waiter := range waiters {
		// 只读快照：显式构造新消息并共享不可变切片，避免复制含 MessageState 锁的整棵树。
		s.enqueue(&agentv1.AgentMessage{
			ServerId: s.cfg.ServerID,
			Payload: &agentv1.AgentMessage_Inventory{Inventory: &agentv1.InventorySnapshot{
				RequestId:       waiter,
				CollectedAtUnix: snapshot.CollectedAtUnix,
				Services:        snapshot.Services,
				Containers:      snapshot.Containers,
				Error:           snapshot.Error,
				Truncated:       snapshot.Truncated,
			}},
		})
	}
}

// dispatch 返回 true 表示面板要求代理终止，调用方应停止会话与重连。
func (s *controlSession) dispatch(message *agentv1.ServerMessage) bool {
	switch payload := message.Payload.(type) {
	case *agentv1.ServerMessage_Ack:
		s.handleAck(payload.Ack)
		changed := s.state.set(payload.Ack.ReadOnly, payload.Ack.FilesEnabled, payload.Ack.TerminalEnabled, payload.Ack.ConfigVersion)
		if changed && payload.Ack.ConfigVersion > 0 {
			s.enqueue(&agentv1.AgentMessage{
				ServerId: s.cfg.ServerID,
				Payload: &agentv1.AgentMessage_ConfigApplied{ConfigApplied: &agentv1.ConfigApplied{
					ConfigVersion: payload.Ack.ConfigVersion,
				}},
			})
		}
		s.state.setUpdatePublicKey(payload.Ack.UpdatePublicKey)

	case *agentv1.ServerMessage_TelemetryPolicy:
		s.runtime.ApplyPolicy(payload.TelemetryPolicy, time.Now())

	case *agentv1.ServerMessage_SessionHeartbeatAck:
		s.runtime.RecordClock(payload.SessionHeartbeatAck.ServerTimeUnixMs)

	case *agentv1.ServerMessage_RefreshCapabilities:
		go s.refreshCapabilities(true)

	case *agentv1.ServerMessage_SessionConfigUpdate:
		update := payload.SessionConfigUpdate
		if s.state.set(update.ReadOnly, update.FilesEnabled, update.TerminalEnabled, update.ConfigVersion) {
			s.enqueue(&agentv1.AgentMessage{
				ServerId: s.cfg.ServerID,
				Payload: &agentv1.AgentMessage_ConfigApplied{ConfigApplied: &agentv1.ConfigApplied{
					ConfigVersion: update.ConfigVersion,
				}},
			})
		}

		// 配置收紧后非阻塞关闭终端与中止上传，避免阻塞控制流分发。
		if s.state.isReadOnly() || !s.state.terminalAllowed() {
			go s.closeTerminalsForStateChange("server_state_changed")
		}
		if s.state.isReadOnly() || !s.state.filesAllowed() {
			go s.abortActiveUploads("server_state_changed")
		}

	case *agentv1.ServerMessage_AgentUpdate:
		if s.state.isReadOnly() {
			s.enqueue(&agentv1.AgentMessage{
				ServerId: s.cfg.ServerID,
				Payload: &agentv1.AgentMessage_AgentUpdateResult{AgentUpdateResult: &agentv1.AgentUpdateResult{
					ReleaseId: payload.AgentUpdate.ReleaseId,
					Success:   false,
					Error:     "服务器处于只读模式，禁止更新代理。",
					ErrorCode: "read_only",
				}},
			})
			return false
		}
		go s.handleAgentUpdate(payload.AgentUpdate)

	case *agentv1.ServerMessage_RefreshInventory:
		requestID := payload.RefreshInventory.RequestId
		go s.pushInventory(requestID)

	case *agentv1.ServerMessage_ExecuteCommand:
		command := payload.ExecuteCommand
		// 上下文与取消登记必须在启动协程前同步完成，避免紧随其后的 CancelRequest 丢失。
		ctx, cancel := context.WithTimeout(s.ctx, commandTimeout)
		s.trackCancel(command.CommandId, cancel)
		go func() {
			defer cancel()
			defer s.untrackCancel(command.CommandId)
			s.executeCommand(ctx, command)
		}()

	case *agentv1.ServerMessage_ApplyAppPlan:
		go s.handleApplyAppPlan(payload.ApplyAppPlan)

	case *agentv1.ServerMessage_InspectAppDeployment:
		go s.handleInspectAppDeployment(payload.InspectAppDeployment)

	case *agentv1.ServerMessage_FetchContainerLogs:
		requestID := payload.FetchContainerLogs.RequestId
		go func() {
			ctx, cancel := context.WithTimeout(s.ctx, 30*time.Second)
			defer cancel()
			if !acquireSlot(ctx, s.logSlots) {
				// 不能静默丢弃：服务端在等这条流，必须回明确错误。
				if bulk := s.currentBulk(); bulk != nil {
					bulk.writeError(requestID, bulkStreamLogs, "quota_exceeded", "并发日志请求已达上限")
				} else {
					s.reportAgentError(requestID, "bulk_unavailable", "数据通道尚未就绪")
				}
				return
			}
			defer func() { <-s.logSlots }()

			s.trackCancel(requestID, cancel)
			defer s.untrackCancel(requestID)
			s.sendContainerLogs(ctx, payload.FetchContainerLogs)
		}()

	case *agentv1.ServerMessage_TerminalOpen:
		go s.openTerminal(payload.TerminalOpen)

	case *agentv1.ServerMessage_TerminalInput:
		s.terminalInput(payload.TerminalInput)

	case *agentv1.ServerMessage_TerminalResize:
		go s.terminalResize(payload.TerminalResize)

	case *agentv1.ServerMessage_TerminalClose:
		s.closeTerminal(payload.TerminalClose)

	case *agentv1.ServerMessage_FileListRequest:
		requestID := payload.FileListRequest.RequestId
		go func() {
			ctx, cancel := context.WithTimeout(s.ctx, 10*time.Second)
			defer cancel()
			if !acquireSlot(ctx, s.listSlots) {
				// 控制流请求没有独立流可关闭，用带错误码前缀的结果让服务端立即失败。
				s.enqueue(fileListMessage(&agentv1.FileListResult{
					RequestId: requestID,
					Path:      payload.FileListRequest.Path,
					Error:     "quota_exceeded: 并发文件请求已达上限",
				}))
				return
			}
			defer func() { <-s.listSlots }()

			s.trackCancel(requestID, cancel)
			defer s.untrackCancel(requestID)
			s.handleFileList(ctx, payload.FileListRequest)
		}()

	case *agentv1.ServerMessage_FileReadRequest:
		requestID := payload.FileReadRequest.RequestId
		go func() {
			ctx, cancel := context.WithTimeout(s.ctx, 10*time.Second)
			defer cancel()
			s.trackCancel(requestID, cancel)
			defer s.untrackCancel(requestID)
			s.handleFileRead(ctx, payload.FileReadRequest)
		}()

	case *agentv1.ServerMessage_FileDownloadRequest:
		transferID := payload.FileDownloadRequest.TransferId
		// 下载不设固定总超时：由进度空闲超时与面板 CancelRequest 控制。
		ctx, cancel := context.WithCancel(s.ctx)
		s.trackCancel(transferID, cancel)
		go func() {
			defer s.untrackCancel(transferID)
			defer cancel()
			if !acquireSlot(ctx, s.downloadSlots) {
				code, message := "quota_exceeded", "并发下载请求已达上限"
				if ctx.Err() != nil {
					code, message = "cancelled", "下载已取消。"
				}
				if bulk := s.currentBulk(); bulk != nil {
					bulk.writeError(transferID, bulkStreamDownload, code, message)
				} else {
					s.reportAgentError(transferID, "bulk_unavailable", "数据通道尚未就绪")
				}
				return
			}
			defer func() { <-s.downloadSlots }()

			if ctx.Err() != nil {
				if bulk := s.currentBulk(); bulk != nil {
					bulk.writeError(transferID, bulkStreamDownload, "cancelled", "下载已取消。")
				} else {
					s.reportAgentError(transferID, "bulk_unavailable", "数据通道尚未就绪")
				}
				return
			}

			s.handleFileDownload(ctx, payload.FileDownloadRequest)
		}()

	case *agentv1.ServerMessage_FileUploadChunk:
		s.handleFileUpload(payload.FileUploadChunk)

	case *agentv1.ServerMessage_FileOpRequest:
		timeout := 300 * time.Second
		switch payload.FileOpRequest.Operation {
		case "compress", "extract", "batch_delete", "batch_move", "chmod":
			// 批量与压缩可能需要遍历大目录，给足面板侧 915s 的等待余量。
			timeout = 900 * time.Second
		default:
			if payload.FileOpRequest.Recursive {
				timeout = 600 * time.Second
			}
		}

		go func() {
			ctx, cancel := context.WithTimeout(s.ctx, timeout)
			defer cancel()
			requestID := payload.FileOpRequest.RequestId
			s.trackCancel(requestID, cancel)
			defer s.untrackCancel(requestID)
			s.handleFileOp(ctx, payload.FileOpRequest)
		}()

	case *agentv1.ServerMessage_CancelRequest:
		s.cancelOperation(payload.CancelRequest.RequestId)

	case *agentv1.ServerMessage_ProcessListRequest:
		go s.handleProcessList(payload.ProcessListRequest)

	case *agentv1.ServerMessage_ServiceDetailRequest:
		go s.handleServiceDetail(payload.ServiceDetailRequest)

	case *agentv1.ServerMessage_CronListRequest:
		go s.handleCronList(payload.CronListRequest)

	case *agentv1.ServerMessage_CronSaveRequest:
		go s.handleCronSave(payload.CronSaveRequest)

	case *agentv1.ServerMessage_CronDeleteRequest:
		go s.handleCronDelete(payload.CronDeleteRequest)

	case *agentv1.ServerMessage_ContainerOpsRequest:
		go s.handleContainerOps(payload.ContainerOpsRequest)

	case *agentv1.ServerMessage_OpenLogStream:
		requestID := payload.OpenLogStream.RequestId
		go func() {
			bulk := s.currentBulk()
			if bulk == nil {
				s.reportAgentError(requestID, "bulk_unavailable", "数据通道尚未就绪")
				return
			}

			if !acquireSlot(s.ctx, s.logSlots) {
				bulk.writeError(requestID, bulkStreamLogFollow, "quota_exceeded", "并发日志流已达上限")
				return
			}
			defer func() { <-s.logSlots }()

			ctx, cancel := context.WithCancel(s.ctx)
			defer cancel()
			s.trackCancel(requestID, cancel)
			defer s.untrackCancel(requestID)
			s.sendLogFollow(ctx, payload.OpenLogStream)
		}()

	case *agentv1.ServerMessage_SessionTerminate:
		log.Printf("面板已注销本服务器代理：%s", payload.SessionTerminate.Reason)
		return true
	}

	return false
}

func (s *controlSession) trackCancel(requestID string, cancel context.CancelFunc) {
	if requestID == "" {
		return
	}

	s.cancelMu.Lock()
	s.cancels[requestID] = cancel
	s.cancelMu.Unlock()
}

func (s *controlSession) untrackCancel(requestID string) {
	if requestID == "" {
		return
	}

	s.cancelMu.Lock()
	delete(s.cancels, requestID)
	s.cancelMu.Unlock()
}

func (s *controlSession) cancelOperation(requestID string) {
	s.cancelMu.Lock()
	cancel, ok := s.cancels[requestID]
	s.cancelMu.Unlock()

	if ok {
		cancel()
	}
}

func acquireSlot(ctx context.Context, slots chan struct{}) bool {
	select {
	case slots <- struct{}{}:
		return true
	case <-ctx.Done():
		return false
	}
}

const (
	// 小于控制面 300 秒 running 对账超时，保证代理超时结果先回到面板。
	commandTimeout     = 240 * time.Second
	commandCacheTTL    = 10 * time.Minute
	maxCommandOutput   = 1 << 20
	commandConcurrency = 2
)

func (s *controlSession) executeCommand(ctx context.Context, command *agentv1.ExecuteCommand) {
	if cached := s.cachedCommand(command.CommandId); cached != nil {
		cached.ErrorCode = "command_duplicate"
		s.enqueueCommandResult(cached)
		return
	}

	result := &agentv1.CommandResult{
		CommandId:       command.CommandId,
		CompletedAtUnix: time.Now().Unix(),
	}

	// 同一代理最多并发执行 2 个命令；等待槽位同样受命令超时与取消约束，避免服务端判失败后仍执行。
	if !acquireSlot(ctx, s.commandSlots) {
		result.Success = false
		result.ExitCode = 1
		if ctx.Err() == context.Canceled {
			result.Error = "命令已取消。"
			result.ErrorCode = "cancelled"
		} else {
			result.Error = "等待执行槽超时。"
			result.ErrorCode = "timeout"
		}
		result.CompletedAtUnix = time.Now().Unix()
		s.finishCommand(result)
		return
	}
	defer func() { <-s.commandSlots }()

	// 槽位与取消同时就绪时 select 可能选中槽位；执行前再确认一次取消状态。
	if ctx.Err() != nil {
		result.Success = false
		result.ExitCode = 1
		if ctx.Err() == context.Canceled {
			result.Error = "命令已取消。"
			result.ErrorCode = "cancelled"
		} else {
			result.Error = "命令执行超时。"
			result.ErrorCode = "timeout"
		}
		result.CompletedAtUnix = time.Now().Unix()
		s.finishCommand(result)
		return
	}

	action, operation, valid := parseAction(command.Action)
	if !valid {
		result.Error = "动作不在白名单内"
		result.ErrorCode = "command_unknown"
		result.ExitCode = 1
		s.finishCommand(result)
		return
	}

	if action != actionSyncInventory && s.state.isReadOnly() {
		result.Error = "服务器处于只读模式，禁止执行控制动作"
		result.ErrorCode = "read_only"
		result.ExitCode = 1
		s.finishCommand(result)
		return
	}

	var output string
	var err error

	switch {
	case action == actionSyncInventory:
		s.pushInventory(command.CommandId)
		output = "库存快照已刷新并上报"

	case strings.HasPrefix(action, "service."):
		output, err = controlService(ctx, operation, command.Target)

	case strings.HasPrefix(action, "container."):
		output, err = containerAction(ctx, operation, command.Target)

	case action == actionProcessSignal:
		pid, pidErr := signalTarget(command.Target)
		if pidErr != nil {
			err = pidErr
			break
		}

		signalName, signalErr := signalFromParams(command.ParamsJson)
		if signalErr != nil {
			err = signalErr
			break
		}

		if err = signalProcess(pid, signalName); err == nil {
			output = fmt.Sprintf("已向 PID %d 发送 %s", pid, signalName)
		}

	default:
		err = fmt.Errorf("不支持的动作: %s", action)
	}

	if len(output) > maxCommandOutput {
		output = output[:maxCommandOutput]
		result.Truncated = true
	}

	result.Output = output
	if err != nil {
		result.Error = err.Error()
		result.ExitCode = 1
		result.ErrorCode = "internal"
		if strings.Contains(err.Error(), "not_supported") {
			result.ErrorCode = "not_supported"
		}
		if ctx.Err() == context.DeadlineExceeded {
			result.ErrorCode = "timeout"
		}
		if ctx.Err() == context.Canceled {
			result.Error = "命令已取消。"
			result.ErrorCode = "cancelled"
		}
	} else {
		result.Success = true
		result.ExitCode = 0
	}

	result.CompletedAtUnix = time.Now().Unix()
	s.finishCommand(result)
}

func (s *controlSession) finishCommand(result *agentv1.CommandResult) {
	s.commandMu.Lock()
	s.commandCache[result.CommandId] = cachedCommand{result: result, at: time.Now()}
	for id, cached := range s.commandCache {
		if time.Since(cached.at) > commandCacheTTL {
			delete(s.commandCache, id)
		}
	}
	s.commandMu.Unlock()

	s.enqueueCommandResult(result)
}

func (s *controlSession) cachedCommand(commandID string) *agentv1.CommandResult {
	s.commandMu.Lock()
	defer s.commandMu.Unlock()

	cached, ok := s.commandCache[commandID]
	if !ok || time.Since(cached.at) > commandCacheTTL {
		return nil
	}

	// 显式复制标量与不可变字符串：不复制 MessageState 锁，也不复制大字符串底层内存。
	return &agentv1.CommandResult{
		CommandId:       cached.result.CommandId,
		Success:         cached.result.Success,
		Output:          cached.result.Output,
		Error:           cached.result.Error,
		ExitCode:        cached.result.ExitCode,
		CompletedAtUnix: cached.result.CompletedAtUnix,
		Truncated:       cached.result.Truncated,
		ErrorCode:       cached.result.ErrorCode,
	}
}

func (s *controlSession) enqueueCommandResult(result *agentv1.CommandResult) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_CommandResult{CommandResult: result},
	})
}

// reportAgentError 上报结构化错误；面板据此展示稳定错误码，而不是静默等待超时。
func (s *controlSession) reportAgentError(requestID, code, message string) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_AgentError{AgentError: &agentv1.AgentError{
			RequestId: requestID,
			Code:      code,
			Message:   message,
			Retryable: code == "quota_exceeded" || code == "bulk_unavailable",
		}},
	})
}

func (s *controlSession) sendContainerLogs(ctx context.Context, request *agentv1.FetchContainerLogs) {
	bulk := s.currentBulk()
	if bulk == nil {
		s.reportAgentError(request.RequestId, "bulk_unavailable", "数据通道尚未就绪")
		return
	}

	requestID := request.RequestId
	reader, err := s.openTargetLogs(ctx, request.ContainerId, int(request.TailLines))
	if err != nil {
		bulk.writeError(requestID, bulkStreamLogs, agentErrorCode(err), err.Error())
		return
	}
	defer reader.Close()

	const chunkSize = 32 * 1024
	const maxBytes = 1 << 20
	buffer := make([]byte, chunkSize)
	hasher := sha256.New()
	total := 0

	for {
		read, readErr := reader.Read(buffer)
		if read > 0 {
			if total+read > maxBytes {
				read = maxBytes - total
			}

			if read > 0 {
				total += read
				hasher.Write(buffer[:read])

				if err := bulk.writeData(
					ctx,
					requestID,
					bulkStreamLogs,
					buffer[:read],
					0,
				); err != nil {
					bulk.writeError(requestID, bulkStreamLogs, agentErrorCode(err), err.Error())
					return
				}
			}

			if total >= maxBytes {
				bulk.writeError(requestID, bulkStreamLogs, "truncated", "日志超过 1MiB 已截断")
				return
			}
		}

		if readErr != nil {
			if readErr == io.EOF {
				_ = bulk.writeEnd(requestID, bulkStreamLogs, hex.EncodeToString(hasher.Sum(nil)), uint64(total))
				return
			}

			bulk.writeError(requestID, bulkStreamLogs, "internal", readErr.Error())
			return
		}
	}
}

// openTargetLogs 先尝试原生程序守护单元日志，未命中再按容器读取。
func (s *controlSession) openTargetLogs(
	ctx context.Context,
	target string,
	tail int,
) (io.ReadCloser, error) {
	if reader, matched, err := s.runner.ensureExecutor(s.ctx).ProcessLogs(ctx, target, tail); matched {
		return reader, err
	}

	return s.runner.openContainerLogs(ctx, target, tail, false)
}
