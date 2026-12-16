package serveragent

import (
	"crypto/rand"
	"encoding/hex"
	"sync"
	"sync/atomic"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const (
	defaultTelemetrySampleInterval = 15 * time.Second
	defaultTelemetryReportInterval = 15 * time.Second
	defaultTelemetryMaxBatch       = 120
)

// telemetryRuntime 保存服务端协商的采集策略、查看租约与时钟偏移。
// 采集循环和会话控制循环共享同一实例，策略变更在下一个调度点生效。
type telemetryRuntime struct {
	mu sync.RWMutex

	defaultSample   time.Duration
	defaultReport   time.Duration
	defaultRevision uint64
	maxBatchSamples int

	activeSample   time.Duration
	activeReport   time.Duration
	activeRevision uint64
	activeLeaseID  string
	activeExpires  time.Time

	clockOffsetMs int64
	batchSeq      atomic.Uint64
}

func newTelemetryRuntime() *telemetryRuntime {
	return &telemetryRuntime{
		defaultSample:   defaultTelemetrySampleInterval,
		defaultReport:   defaultTelemetryReportInterval,
		defaultRevision: 1,
		maxBatchSamples: defaultTelemetryMaxBatch,
		activeSample:    defaultTelemetrySampleInterval,
		activeReport:    defaultTelemetryReportInterval,
		activeRevision:  1,
	}
}

func newAgentInstanceID() string {
	buffer := make([]byte, 16)
	if _, err := rand.Read(buffer); err != nil {
		return hex.EncodeToString([]byte(time.Now().Format("20060102150405")))
	}
	return hex.EncodeToString(buffer)
}

func durationFromMs(value int32, fallback time.Duration) time.Duration {
	if value <= 0 {
		return fallback
	}
	parsed := time.Duration(value) * time.Millisecond
	if parsed < 200*time.Millisecond {
		return 200 * time.Millisecond
	}
	if parsed > 5*time.Minute {
		return 5 * time.Minute
	}
	return parsed
}

func (r *telemetryRuntime) ApplyAck(ack *agentv1.SessionAck, now time.Time) {
	if ack == nil {
		return
	}
	r.mu.Lock()
	defer r.mu.Unlock()

	r.defaultSample = durationFromMs(ack.TelemetrySampleIntervalMs, defaultTelemetrySampleInterval)
	r.defaultReport = durationFromMs(ack.TelemetryReportIntervalMs, defaultTelemetryReportInterval)
	if ack.TelemetryPolicyRevision > 0 {
		r.defaultRevision = ack.TelemetryPolicyRevision
	}
	if ack.MaxBatchSamples > 0 {
		r.maxBatchSamples = clamp(int(ack.MaxBatchSamples), 1, 240)
	}

	r.activeSample = r.defaultSample
	r.activeReport = r.defaultReport
	r.activeRevision = r.defaultRevision
	r.activeLeaseID = ""
	r.activeExpires = time.Time{}

	if ack.ServerTimeUnix > 0 && r.clockOffsetMs == 0 {
		r.clockOffsetMs = ack.ServerTimeUnix*1000 - now.UnixMilli()
	}
}

func (r *telemetryRuntime) ApplyPolicy(policy *agentv1.TelemetryPolicy, now time.Time) {
	if policy == nil {
		return
	}
	r.mu.Lock()
	defer r.mu.Unlock()

	if policy.LeaseId == "" {
		r.defaultSample = durationFromMs(policy.SampleIntervalMs, r.defaultSample)
		r.defaultReport = durationFromMs(policy.ReportIntervalMs, r.defaultReport)
		if policy.Revision > 0 {
			r.defaultRevision = policy.Revision
		}
		if policy.MaxBatchSamples > 0 {
			r.maxBatchSamples = clamp(int(policy.MaxBatchSamples), 1, 240)
		}
		r.activeSample = r.defaultSample
		r.activeReport = r.defaultReport
		r.activeRevision = r.defaultRevision
		r.activeLeaseID = ""
		r.activeExpires = time.Time{}
		return
	}

	r.activeSample = durationFromMs(policy.SampleIntervalMs, time.Second)
	r.activeReport = durationFromMs(policy.ReportIntervalMs, 2*time.Second)
	if policy.Revision > 0 {
		r.activeRevision = policy.Revision
	}
	if policy.MaxBatchSamples > 0 {
		r.maxBatchSamples = clamp(int(policy.MaxBatchSamples), 1, 240)
	}
	r.activeLeaseID = policy.LeaseId
	if policy.ExpiresAtUnixMs > 0 {
		r.activeExpires = time.UnixMilli(policy.ExpiresAtUnixMs)
	}
	_ = now
}

func (r *telemetryRuntime) expireLocked(now time.Time) {
	if r.activeLeaseID == "" || r.activeExpires.IsZero() {
		return
	}
	serverNow := time.UnixMilli(now.UnixMilli() + r.clockOffsetMs)
	if serverNow.After(r.activeExpires) {
		r.activeSample = r.defaultSample
		r.activeReport = r.defaultReport
		r.activeRevision = r.defaultRevision
		r.activeLeaseID = ""
		r.activeExpires = time.Time{}
	}
}

func (r *telemetryRuntime) SampleInterval() time.Duration {
	r.mu.Lock()
	defer r.mu.Unlock()
	r.expireLocked(time.Now())
	return r.activeSample
}

func (r *telemetryRuntime) ReportInterval() time.Duration {
	r.mu.Lock()
	defer r.mu.Unlock()
	r.expireLocked(time.Now())
	return r.activeReport
}

func (r *telemetryRuntime) MaxBatchSamples() int {
	r.mu.RLock()
	defer r.mu.RUnlock()
	return r.maxBatchSamples
}

func (r *telemetryRuntime) PolicyRevision() uint64 {
	r.mu.Lock()
	defer r.mu.Unlock()
	r.expireLocked(time.Now())
	return r.activeRevision
}

func (r *telemetryRuntime) SampleIntervalMs() int32 {
	r.mu.Lock()
	defer r.mu.Unlock()
	r.expireLocked(time.Now())
	return int32(r.activeSample / time.Millisecond)
}

func (r *telemetryRuntime) ReportIntervalSeconds() int {
	seconds := int(r.ReportInterval() / time.Second)
	if seconds < 1 {
		return 1
	}
	if seconds > 60 {
		return 60
	}
	return seconds
}

func (r *telemetryRuntime) RecordClock(serverTimeMs int64) {
	if serverTimeMs <= 0 {
		return
	}
	r.mu.Lock()
	r.clockOffsetMs = serverTimeMs - time.Now().UnixMilli()
	r.mu.Unlock()
}

func (r *telemetryRuntime) ServerNowMs() int64 {
	r.mu.RLock()
	offset := r.clockOffsetMs
	r.mu.RUnlock()
	return time.Now().UnixMilli() + offset
}

func (r *telemetryRuntime) NextBatchSeq() uint64 {
	return r.batchSeq.Add(1)
}
