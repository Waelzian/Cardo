package agent

import (
	"context"
	"encoding/json"
	"fmt"
	"log"
	"strings"
	"time"

	"cardo-agent/internal/api"
	agentv1 "cardo-agent/internal/proto/agentv1"

	"google.golang.org/grpc/codes"
	"google.golang.org/grpc/status"
)

func (r *Runner) sessionHeartbeatLoop(session *gatewaySession, interval time.Duration) {
	ticker := time.NewTicker(interval)
	defer ticker.Stop()

	for {
		if err := r.sendSessionHeartbeat(session); err != nil {
			log.Printf("gRPC 心跳失败: %v", err)
			r.setLastFailure(err)
		}
		select {
		case <-session.ctx.Done():
			return
		case <-ticker.C:
		}
	}
}

func (r *Runner) sendSessionHeartbeat(session *gatewaySession) error {
	manifest, err := r.runtime.Manifest()
	if err != nil {
		return err
	}
	raw, err := json.Marshal(manifest)
	if err != nil {
		return err
	}
	if err := r.reconcileOverlay(session.ctx); err != nil {
		r.events.Add("overlay.sync_failed", err.Error(), nil)
	}

	code, message, at := r.lastErrorInfo()
	ok := session.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_GatewayHeartbeat{
			GatewayHeartbeat: &agentv1.GatewayHeartbeat{
				SentAtUnix:       time.Now().Unix(),
				ConfigHash:       manifest.ConfigHash,
				RuntimeManifest:  string(raw),
				LastErrorCode:    code,
				LastErrorMessage: message,
				LastErrorAtUnix:  at,
				ConfigRevision:   0,
			},
		},
	})
	if !ok {
		return fmt.Errorf("会话发送队列已关闭")
	}
	return nil
}

func (s *gatewaySession) recvLoop() error {
	for {
		message, err := s.stream.Recv()
		if err != nil {
			return classifySessionError(err)
		}

		switch payload := message.Payload.(type) {
		case *agentv1.ServerMessage_GatewayCommand:
			s.handleCommand(payload.GatewayCommand)
		case *agentv1.ServerMessage_GatewayCommandCancel:
			s.cancelCommand(payload.GatewayCommandCancel.CommandId)
		case *agentv1.ServerMessage_GatewayHeartbeatAck:
			if payload.GatewayHeartbeatAck.Draining {
				s.draining.Store(true)
			}
		case *agentv1.ServerMessage_SessionTerminate:
			return s.handleTerminate(payload.SessionTerminate)
		}
	}
}

func (s *gatewaySession) handleTerminate(terminate *agentv1.SessionTerminate) error {
	reason := strings.ToLower(strings.TrimSpace(terminate.Reason))
	terminateLog(reason)

	switch reason {
	case "draining":
		s.draining.Store(true)
		s.wg.Wait()
		return errDraining
	case "revoked", "replaced":
		s.cancelAllCommands()
		return errTerminated
	default:
		s.cancelAllCommands()
		return errTerminated
	}
}

func handleTerminateReason(reason string) error {
	switch strings.ToLower(strings.TrimSpace(reason)) {
	case "draining":
		return errDraining
	case "revoked", "replaced":
		return errTerminated
	default:
		return errTerminated
	}
}

func (s *gatewaySession) handleCommand(command *agentv1.GatewayCommand) {
	if command == nil || command.CommandId == "" {
		return
	}
	if s.draining.Load() {
		return
	}
	if isEphemeralCommand(command.Kind) {
		s.handleEphemeralCommand(command)
		return
	}
	if cached, ok := s.r.cache.Get(command.CommandId); ok {
		s.enqueueResult(&cached, nil)
		return
	}
	if s.readOnly.Load() && isMutatingCommand(command.Kind) {
		s.enqueueResult(&cachedResult{
			CommandID:      command.CommandId,
			IdempotencyKey: command.IdempotencyKey,
			Status:         "failed",
			Error:          "网关处于只读模式，禁止执行变更命令。",
			ErrorCode:      "read_only",
			CompletedAt:    time.Now().UnixMilli(),
		}, nil)
		return
	}

	s.mu.Lock()
	if _, active := s.active[command.CommandId]; active || s.closed {
		s.mu.Unlock()
		return
	}
	var commandCtx context.Context
	var cancel context.CancelFunc
	if command.DeadlineUnixMs > 0 {
		commandCtx, cancel = context.WithDeadline(s.ctx, time.UnixMilli(command.DeadlineUnixMs))
	} else {
		commandCtx, cancel = context.WithCancel(s.ctx)
	}
	s.active[command.CommandId] = cancel
	s.mu.Unlock()

	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_GatewayCommandAccepted{
			GatewayCommandAccepted: &agentv1.GatewayCommandAccepted{
				CommandId:      command.CommandId,
				IdempotencyKey: command.IdempotencyKey,
			},
		},
	})

	slot := slotForKind(command.Kind)
	s.wg.Add(1)
	go func() {
		defer s.wg.Done()
		defer cancel()
		defer s.untrackCommand(command.CommandId)

		if !s.acquireSlot(slot, commandCtx) {
			s.enqueueResult(&cachedResult{
				CommandID:      command.CommandId,
				IdempotencyKey: command.IdempotencyKey,
				Status:         "canceled",
				Error:          "命令已取消。",
				ErrorCode:      "canceled",
				CompletedAt:    time.Now().UnixMilli(),
			}, nil)
			return
		}
		defer s.releaseSlot(slot)

		if commandCtx.Err() != nil {
			s.enqueueResult(&cachedResult{
				CommandID:      command.CommandId,
				IdempotencyKey: command.IdempotencyKey,
				Status:         "canceled",
				Error:          "命令已取消。",
				ErrorCode:      "canceled",
				CompletedAt:    time.Now().UnixMilli(),
			}, nil)
			return
		}

		s.enqueue(&agentv1.AgentMessage{
			Payload: &agentv1.AgentMessage_GatewayCommandProgress{
				GatewayCommandProgress: &agentv1.GatewayCommandProgress{
					CommandId: command.CommandId,
					Stage:     "execute",
					Status:    "running",
				},
			},
		})

		result := s.r.execute(commandCtx, api.CommandEnvelope{
			ID:      command.CommandId,
			Kind:    command.Kind,
			Payload: json.RawMessage(command.PayloadJson),
		})
		cached := s.r.cacheResult(command.CommandId, command.IdempotencyKey, result)
		s.enqueueResult(&cached, func() { s.r.cache.MarkReported(command.CommandId) })
	}()
}

func (s *gatewaySession) handleEphemeralCommand(command *agentv1.GatewayCommand) {
	s.mu.Lock()
	if _, active := s.active[command.CommandId]; active || s.closed {
		s.mu.Unlock()
		return
	}
	var commandCtx context.Context
	var cancel context.CancelFunc
	if command.DeadlineUnixMs > 0 {
		commandCtx, cancel = context.WithDeadline(s.ctx, time.UnixMilli(command.DeadlineUnixMs))
	} else {
		commandCtx, cancel = context.WithCancel(s.ctx)
	}
	s.active[command.CommandId] = cancel
	s.mu.Unlock()

	s.wg.Add(1)
	go func() {
		defer s.wg.Done()
		defer cancel()
		defer s.untrackCommand(command.CommandId)

		result := s.r.executeEphemeral(commandCtx, s.readOnly.Load(), api.CommandEnvelope{
			ID:      command.CommandId,
			Kind:    command.Kind,
			Payload: json.RawMessage(command.PayloadJson),
		})
		resultJSON, err := marshalCommandResult(result)
		if err != nil && result.Status == "succeeded" {
			result.Status = "failed"
			result.Error = err.Error()
			result.ErrorCode = "marshal_failed"
			resultJSON = ""
		}
		s.enqueueResult(&cachedResult{
			CommandID:      command.CommandId,
			IdempotencyKey: command.IdempotencyKey,
			Status:         result.Status,
			ResultJSON:     resultJSON,
			Error:          result.Error,
			ErrorCode:      result.ErrorCode,
			CompletedAt:    time.Now().UnixMilli(),
		}, nil)
	}()
}

func (s *gatewaySession) cancelCommand(commandID string) {
	s.mu.Lock()
	cancel := s.active[commandID]
	s.mu.Unlock()
	if cancel != nil {
		cancel()
	}
}

func (s *gatewaySession) cancelAllCommands() {
	s.mu.Lock()
	cancels := make([]context.CancelFunc, 0, len(s.active))
	for _, cancel := range s.active {
		cancels = append(cancels, cancel)
	}
	s.mu.Unlock()
	for _, cancel := range cancels {
		cancel()
	}
}

func (s *gatewaySession) untrackCommand(commandID string) {
	s.mu.Lock()
	delete(s.active, commandID)
	s.mu.Unlock()
}

func (s *gatewaySession) acquireSlot(slot string, ctx context.Context) bool {
	s.mu.Lock()
	ch, ok := s.slots[slot]
	if !ok {
		ch = make(chan struct{}, 1)
		s.slots[slot] = ch
	}
	s.mu.Unlock()
	select {
	case ch <- struct{}{}:
		return true
	case <-ctx.Done():
		return false
	}
}

func (s *gatewaySession) releaseSlot(slot string) {
	s.mu.Lock()
	ch := s.slots[slot]
	s.mu.Unlock()
	if ch != nil {
		select {
		case <-ch:
		default:
		}
	}
}

func slotForKind(kind string) string {
	switch kind {
	case "plugin.install", "plugin.uninstall", "plugin.rollback", "stream.applyProfile":
		return "install"
	case "plugin.reload":
		return "reload"
	default:
		return "observe"
	}
}

func classifySessionError(err error) error {
	if err == nil {
		return nil
	}
	if st, ok := status.FromError(err); ok {
		switch st.Code() {
		case codes.Unauthenticated, codes.PermissionDenied:
			return fmt.Errorf("%w: %s", errUnauthorized, st.Message())
		case codes.FailedPrecondition:
			if strings.Contains(st.Message(), "protocolVersion") {
				return fmt.Errorf("%w: %s", errTerminated, st.Message())
			}
		}
	}
	return err
}
