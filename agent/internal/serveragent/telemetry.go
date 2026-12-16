package serveragent

import (
	"context"
	"fmt"
	"runtime"
	"sync"
	"time"

	"cardo-agent/internal/agent"
	agentv1 "cardo-agent/internal/proto/agentv1"

	"github.com/shirou/gopsutil/v4/cpu"
	"github.com/shirou/gopsutil/v4/host"
	"github.com/shirou/gopsutil/v4/mem"
)

const (
	telemetryBufferSize   = 300
	telemetryDiskInterval = 15 * time.Second
	telemetryDiskWindows  = 30 * time.Second
	telemetryReportRetry  = 3 * time.Second
)

// sampleBuffer 保存最近的有界样本；跨重连保留，收到服务端确认后移除。
type sampleBuffer struct {
	mu      sync.Mutex
	items   []*agentv1.TelemetrySample
	nextSeq uint64
}

func (b *sampleBuffer) add(sample *agentv1.TelemetrySample) {
	b.mu.Lock()
	defer b.mu.Unlock()

	if len(b.items) >= telemetryBufferSize {
		b.items = b.items[1:]
	}

	b.nextSeq++
	sample.Seq = b.nextSeq
	b.items = append(b.items, sample)
}

func (b *sampleBuffer) snapshot() []*agentv1.TelemetrySample {
	b.mu.Lock()
	defer b.mu.Unlock()

	return append([]*agentv1.TelemetrySample(nil), b.items...)
}

func (b *sampleBuffer) len() int {
	b.mu.Lock()
	defer b.mu.Unlock()
	return len(b.items)
}

func (b *sampleBuffer) dropThrough(seq uint64) {
	if seq == 0 {
		return
	}

	b.mu.Lock()
	defer b.mu.Unlock()

	cut := 0
	for cut < len(b.items) && b.items[cut].Seq <= seq {
		cut++
	}
	if cut > 0 {
		b.items = b.items[cut:]
	}
}

// dropSent 只在服务端未返回序号确认时按已发送前缀移除样点。
func (b *sampleBuffer) dropSent(sent []*agentv1.TelemetrySample) {
	b.mu.Lock()
	defer b.mu.Unlock()

	for _, sample := range sent {
		if len(b.items) == 0 || b.items[0] != sample {
			continue
		}
		b.items = b.items[1:]
	}
}

type hostSpecs struct {
	agentVersion     string
	os               string
	arch             string
	kernel           string
	cpuCores         int32
	memoryTotalBytes int64
	hostInstance     string
	capabilities     []string
	dockerAvailable  bool
	dockerVersion    string
	dockerAPIVersion string
	dockerOS         string
}

func collectSpecs() hostSpecs {
	specs := hostSpecs{
		agentVersion: agent.Version,
		os:           runtime.GOOS,
		arch:         runtime.GOARCH,
	}

	if info, err := host.Info(); err == nil {
		specs.kernel = info.KernelVersion
		specs.hostInstance = info.HostID
		if specs.hostInstance == "" {
			specs.hostInstance = info.Hostname
		}
	}

	if cores, err := cpu.Counts(true); err == nil {
		specs.cpuCores = int32(cores)
	}

	if memory, err := mem.VirtualMemory(); err == nil {
		specs.memoryTotalBytes = int64(memory.Total)
	}

	return specs
}

// telemetryLoop 按服务端协商的策略采集样本并批量上报；上报失败只记录 last_error，不拆 Session。
func (r *Runner) telemetryLoop(
	ctx context.Context,
	client agentv1.AgentControlClient,
	runtimeState *telemetryRuntime,
) error {
	specs := collectSpecs()
	specs.dockerAvailable, specs.dockerVersion, specs.dockerAPIVersion, specs.dockerOS =
		r.dockerFacts(ctx)
	statuses := collectCapabilityStatuses(ctx, specs.dockerAvailable)
	specs.capabilities = availableCapabilities(statuses)
	sampler := &sampler{}
	primeTelemetry(sampler)

	diskInterval := telemetryDiskInterval
	if runtime.GOOS == "windows" {
		diskInterval = telemetryDiskWindows
	}
	disks, diskIO := collectDiskSnapshot()

	ticker := time.NewTicker(time.Second)
	defer ticker.Stop()
	diskTicker := time.NewTicker(diskInterval)
	defer diskTicker.Stop()

	var lastSampleAt time.Time
	var lastReportAt time.Time

	for {
		select {
		case <-ctx.Done():
			return ctx.Err()

		case <-diskTicker.C:
			nextDisks, nextIO := collectDiskSnapshot()
			disks, diskIO = nextDisks, nextIO

		case now := <-ticker.C:
			sampleInterval := runtimeState.SampleInterval()
			if lastSampleAt.IsZero() || now.Sub(lastSampleAt) >= sampleInterval {
				lastSampleAt = now
				sample, err := collectSample(sampler, disks, diskIO)
				if err != nil {
					r.setTelemetryError(err)
				} else {
					timestamp := runtimeState.ServerNowMs()
					if intervalMs := sampleInterval.Milliseconds(); intervalMs > 0 {
						timestamp -= timestamp % intervalMs
					}
					sample.SampledAtUnixMs = timestamp
					r.telemetry.add(sample)
				}
			}

			reportInterval := runtimeState.ReportInterval()
			if r.telemetry.len() == 0 {
				continue
			}
			if !lastReportAt.IsZero() && now.Sub(lastReportAt) < reportInterval {
				continue
			}

			if err := r.sendTelemetryBatch(ctx, client, specs, runtimeState); err != nil {
				r.setTelemetryError(err)
				lastReportAt = now.Add(telemetryReportRetry - reportInterval)
				continue
			}

			lastReportAt = now
			r.clearTelemetryError()
		}
	}
}

func (r *Runner) sendTelemetryBatch(
	ctx context.Context,
	client agentv1.AgentControlClient,
	specs hostSpecs,
	runtimeState *telemetryRuntime,
) error {
	samples := r.telemetry.snapshot()
	maxBatch := runtimeState.MaxBatchSamples()
	if maxBatch <= 0 {
		maxBatch = defaultTelemetryMaxBatch
	}
	if len(samples) > maxBatch {
		samples = samples[:maxBatch]
	}
	if len(samples) == 0 {
		return nil
	}

	batch := buildBatch(
		r.cfg.ServerID,
		r.instanceID,
		specs,
		samples,
		r.cfg.FilesRoots,
		r.telemetryError(),
		runtimeState)

	rpcCtx, cancel := context.WithTimeout(ctx, 8*time.Second)
	defer cancel()

	response, err := client.ReportTelemetry(rpcCtx, batch)
	if err != nil {
		return err
	}

	if response != nil && response.ServerTimeUnixMs > 0 {
		runtimeState.RecordClock(response.ServerTimeUnixMs)
	}

	if response != nil && response.Status != "" && response.Status != "accepted" {
		return fmt.Errorf("遥测批次被拒绝: %s", response.Status)
	}

	if response != nil && response.AcceptedThroughSampleSeq > 0 {
		r.telemetry.dropThrough(response.AcceptedThroughSampleSeq)
	} else {
		r.telemetry.dropSent(samples)
	}

	return nil
}

func buildBatch(
	serverID string,
	instanceID string,
	specs hostSpecs,
	samples []*agentv1.TelemetrySample,
	filesRoots []string,
	lastError string,
	runtimeState *telemetryRuntime,
) *agentv1.TelemetryBatch {
	return &agentv1.TelemetryBatch{
		ServerId:              serverID,
		AgentVersion:          specs.agentVersion,
		Os:                    specs.os,
		Arch:                  specs.arch,
		Kernel:                specs.kernel,
		CpuCores:              specs.cpuCores,
		MemoryTotalBytes:      specs.memoryTotalBytes,
		Capabilities:          specs.capabilities,
		HostInstance:          specs.hostInstance,
		ReportIntervalSeconds: uint32(runtimeState.ReportIntervalSeconds()),
		LastError:             lastError,
		Samples:               samples,
		FilesRoots:            filesRoots,
		DockerAvailable:       specs.dockerAvailable,
		DockerVersion:         specs.dockerVersion,
		DockerApiVersion:      specs.dockerAPIVersion,
		DockerOs:              specs.dockerOS,
		AgentInstanceId:       instanceID,
		BatchSeq:              runtimeState.NextBatchSeq(),
		PolicyRevision:        runtimeState.PolicyRevision(),
		SampleIntervalMs:      runtimeState.SampleIntervalMs(),
	}
}

func (r *Runner) setTelemetryError(err error) {
	r.telemetryMu.Lock()
	defer r.telemetryMu.Unlock()

	r.telemetryLastError = err.Error()
}

func (r *Runner) clearTelemetryError() {
	r.telemetryMu.Lock()
	defer r.telemetryMu.Unlock()

	r.telemetryLastError = ""
}

func (r *Runner) telemetryError() string {
	r.telemetryMu.Lock()
	defer r.telemetryMu.Unlock()

	return r.telemetryLastError
}
