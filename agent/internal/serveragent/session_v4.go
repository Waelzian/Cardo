package serveragent

import (
	"context"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

func (s *controlSession) handleAck(ack *agentv1.SessionAck) {
	if ack == nil {
		return
	}

	if s.runtime != nil {
		s.runtime.ApplyAck(ack, time.Now())
	}

	intervalMs := ack.HeartbeatIntervalMs
	if intervalMs <= 0 {
		intervalMs = ack.HeartbeatSeconds * 1000
	}
	if intervalMs <= 0 {
		intervalMs = 10_000
	}

	s.metaMu.Lock()
	s.sessionID = ack.SessionId
	s.heartbeatInterval = time.Duration(intervalMs) * time.Millisecond
	s.metaMu.Unlock()

	s.readyOnce.Do(func() { close(s.ready) })
}

func (s *controlSession) heartbeatLoop() {
	select {
	case <-s.ctx.Done():
		return
	case <-s.ready:
	}

	s.sendHeartbeat()

	s.metaMu.Lock()
	interval := s.heartbeatInterval
	s.metaMu.Unlock()
	if interval <= 0 {
		interval = 10 * time.Second
	}

	ticker := time.NewTicker(interval)
	defer ticker.Stop()

	for {
		select {
		case <-s.ctx.Done():
			return
		case <-ticker.C:
			s.sendHeartbeat()
		}
	}
}

func (s *controlSession) sendHeartbeat() {
	s.metaMu.Lock()
	s.heartbeatSeq++
	seq := s.heartbeatSeq
	sessionID := s.sessionID
	s.metaMu.Unlock()

	s.enqueue(&agentv1.AgentMessage{
		ServerId:   s.cfg.ServerID,
		SentAtUnix: time.Now().Unix(),
		Payload: &agentv1.AgentMessage_SessionHeartbeat{SessionHeartbeat: &agentv1.SessionHeartbeat{
			SessionId:            sessionID,
			Seq:                  seq,
			SentAtUnixMs:         time.Now().UnixMilli(),
			AppliedConfigVersion: s.state.currentVersion(),
		}},
	})
}

func (s *controlSession) capabilitiesLoop() {
	ticker := time.NewTicker(60 * time.Second)
	defer ticker.Stop()

	for {
		select {
		case <-s.ctx.Done():
			return
		case <-ticker.C:
			s.refreshCapabilities(false)
		}
	}
}

func (s *controlSession) refreshCapabilities(force bool) {
	ctx, cancel := context.WithTimeout(s.ctx, 5*time.Second)
	defer cancel()

	dockerAvailable, _, _, _ := s.runner.dockerFacts(ctx)
	statuses := collectCapabilityStatuses(ctx, dockerAvailable)
	report := buildCapabilityReport(statuses, 0, time.Now())
	hash, err := capabilityReportFingerprint(report)
	if err != nil {
		return
	}

	s.capMu.Lock()
	defer s.capMu.Unlock()

	if !force && hash == s.capabilityHash {
		return
	}

	s.capabilityRevision++
	if s.capabilityRevision == 0 {
		s.capabilityRevision = 1
	}
	report.Revision = s.capabilityRevision
	s.capabilityHash = hash

	s.enqueue(&agentv1.AgentMessage{
		ServerId:   s.cfg.ServerID,
		SentAtUnix: time.Now().Unix(),
		Payload:    &agentv1.AgentMessage_CapabilityReport{CapabilityReport: report},
	})
}
