package agent

import (
	"context"
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"log"
	"runtime"
	"sync"
	"sync/atomic"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"

	"google.golang.org/grpc"
)

var (
	errTerminated   = errors.New("agent terminated by panel")
	errDraining     = errors.New("agent drained")
	errUnauthorized = errors.New("agent unauthorized")
)

type outboundMessage struct {
	message *agentv1.AgentMessage
	onSent  func()
}

type gatewaySession struct {
	r      *Runner
	stream agentv1.AgentControl_SessionClient
	ctx    context.Context
	cancel context.CancelFunc

	outbox chan outboundMessage

	mu     sync.Mutex
	active map[string]context.CancelFunc
	slots  map[string]chan struct{}
	wg     sync.WaitGroup
	closed bool

	draining atomic.Bool
	readOnly atomic.Bool
}

func newGatewaySession(
	r *Runner,
	stream agentv1.AgentControl_SessionClient,
	ctx context.Context,
	cancel context.CancelFunc,
) *gatewaySession {
	return &gatewaySession{
		r:      r,
		stream: stream,
		ctx:    ctx,
		cancel: cancel,
		outbox: make(chan outboundMessage, 128),
		active: make(map[string]context.CancelFunc),
		slots:  make(map[string]chan struct{}),
	}
}

func (r *Runner) runSession(ctx context.Context) error {
	creds, err := gatewayCredentials(r.cfg)
	if err != nil {
		return err
	}
	target, err := gatewayTarget(r.cfg.PanelURL)
	if err != nil {
		return err
	}

	conn, err := grpc.NewClient(target, grpc.WithTransportCredentials(creds))
	if err != nil {
		return err
	}
	defer conn.Close()

	client := agentv1.NewAgentControlClient(conn)
	runCtx, cancel := context.WithCancel(ctx)
	defer cancel()

	stream, err := client.Session(runCtx)
	if err != nil {
		return classifySessionError(err)
	}

	manifest, err := r.runtime.Manifest()
	if err != nil {
		return err
	}
	rawManifest, err := json.Marshal(manifest)
	if err != nil {
		return err
	}

	nonce := make([]byte, 16)
	_, _ = rand.Read(nonce)

	if err := stream.Send(&agentv1.AgentMessage{
		ServerId:   r.cfg.AgentID,
		SentAtUnix: time.Now().Unix(),
		Payload: &agentv1.AgentMessage_Hello{Hello: &agentv1.SessionHello{
			AgentVersion:    Version,
			Os:              runtime.GOOS,
			Arch:            runtime.GOARCH,
			Capabilities:    []string{"commands", "events", "heartbeat", "cancel"},
			ProtocolVersion: 3,
			SentAtUnix:      time.Now().Unix(),
			Roles:           []string{"gateway"},
			AgentId:         r.cfg.AgentID,
			RuntimeManifest: string(rawManifest),
			Nonce:           hex.EncodeToString(nonce),
			ConfigRevision:  0,
		}},
	}); err != nil {
		return classifySessionError(err)
	}

	ackMsg, err := stream.Recv()
	if err != nil {
		return classifySessionError(err)
	}
	if terminate := ackMsg.GetSessionTerminate(); terminate != nil {
		return handleTerminateReason(terminate.Reason)
	}
	ack := ackMsg.GetAck()
	if ack == nil {
		return fmt.Errorf("网关代理握手未收到 SessionAck")
	}
	if ack.ProtocolVersion != 0 && ack.ProtocolVersion < 3 {
		return fmt.Errorf("面板协商协议版本过低: %d", ack.ProtocolVersion)
	}
	if ack.AgentStatus == "draining" {
		return errDraining
	}

	session := newGatewaySession(r, stream, runCtx, cancel)
	session.readOnly.Store(ack.ReadOnly)
	sendErr := make(chan error, 1)
	go func() { sendErr <- session.sendLoop() }()

	interval := time.Duration(ack.HeartbeatSeconds) * time.Second
	if interval <= 0 {
		interval = time.Duration(r.cfg.HeartbeatSeconds) * time.Second
	}
	if interval <= 0 {
		interval = 15 * time.Second
	}

	// 重连后补发事件摘要与未确认命令结果。
	session.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_GatewayEvents{
			GatewayEvents: r.events.Batch(true, fmt.Sprintf("buffered %d events", len(r.events.Snapshot()))),
		},
	})
	for _, cached := range r.cache.Unreported() {
		item := cached
		session.enqueueResult(&item, func() { r.cache.MarkReported(item.CommandID) })
	}

	go r.sessionHeartbeatLoop(session, interval)

	recvErr := make(chan error, 1)
	go func() { recvErr <- session.recvLoop() }()

	var resultErr error
	select {
	case resultErr = <-recvErr:
	case resultErr = <-sendErr:
		resultErr = classifySessionError(resultErr)
	case <-ctx.Done():
		resultErr = ctx.Err()
	}

	if errors.Is(resultErr, errDraining) {
		session.closeOutbox()
		select {
		case sendResult := <-sendErr:
			if sendResult != nil {
				resultErr = sendResult
			}
		case <-time.After(2 * time.Second):
		}
		cancel()
		return errDraining
	}

	cancel()
	session.closeOutbox()
	return resultErr
}

func (s *gatewaySession) sendLoop() error {
	for item := range s.outbox {
		if err := s.stream.Send(item.message); err != nil {
			return classifySessionError(err)
		}
		if item.onSent != nil {
			item.onSent()
		}
	}
	return nil
}

func (s *gatewaySession) closeOutbox() {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.closed {
		return
	}
	s.closed = true
	close(s.outbox)
}

func (s *gatewaySession) enqueue(message *agentv1.AgentMessage) bool {
	return s.enqueueItem(outboundMessage{message: message})
}

func (s *gatewaySession) enqueueItem(item outboundMessage) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.closed {
		return false
	}
	select {
	case s.outbox <- item:
		return true
	case <-s.ctx.Done():
		return false
	}
}

func (s *gatewaySession) enqueueResult(cached *cachedResult, onSent func()) {
	message := &agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_GatewayCommandResult{
			GatewayCommandResult: &agentv1.GatewayCommandResult{
				CommandId:         cached.CommandID,
				IdempotencyKey:    cached.IdempotencyKey,
				Status:            cached.Status,
				ResultJson:        cached.ResultJSON,
				Error:             cached.Error,
				ErrorCode:         cached.ErrorCode,
				CompletedAtUnixMs: cached.CompletedAt,
			},
		},
	}
	s.enqueueItem(outboundMessage{message: message, onSent: onSent})
}

func terminateLog(reason string) {
	log.Printf("面板发送会话终止: %s", reason)
}
