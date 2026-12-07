package serveragent

import (
	"context"
	"log"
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
	telemetryBatchInterval = 5 * time.Second
	telemetryBufferSize    = 60
	telemetryDiskInterval  = 15 * time.Second
	telemetryDiskWindows   = 30 * time.Second
)

// sampleBuffer 保存最近 60 秒的 1s 样本；跨重连保留，发送成功后再移除。
type sampleBuffer struct {
	mu    sync.Mutex
	items []*agentv1.TelemetrySample
}

func (b *sampleBuffer) add(sample *agentv1.TelemetrySample) {
	b.mu.Lock()
	defer b.mu.Unlock()

	if len(b.items) >= telemetryBufferSize {
		b.items = b.items[1:]
	}

	b.items = append(b.items, sample)
}

func (b *sampleBuffer) snapshot() []*agentv1.TelemetrySample {
	b.mu.Lock()
	defer b.mu.Unlock()

	return append([]*agentv1.TelemetrySample(nil), b.items...)
}

func (b *sampleBuffer) drop(count int) {
	b.mu.Lock()
	defer b.mu.Unlock()

	if count >= len(b.items) {
		b.items = nil
		return
	}

	b.items = b.items[count:]
}

// dropSent 只移除已成功上报的样点。RPC 期间新采集的样点仍保留在缓冲，
// 不能按发送时的长度整体截断，否则重连补发期间会丢掉新样点。
func (b *sampleBuffer) dropSent(sent []*agentv1.TelemetrySample) {
	b.mu.Lock()
	defer b.mu.Unlock()

	for _, sample := range sent {
		if len(b.items) == 0 || b.items[0] != sample {
			// 环形缓冲可能已裁掉部分旧样点；继续按顺序找仍在前缀中的已上报样点。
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
		capabilities: []string{
			"telemetry", "certificate-renew", "session-control", "inventory", "terminal", "files",
		},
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

// telemetryLoop 分频采集并按 5s 批量上报。上报失败只记录 last_error，不拆 Session；
// 证书续期成功时返回 nil，让外层用新证书重新握手。
func (r *Runner) telemetryLoop(ctx context.Context, client agentv1.AgentControlClient) error {
	specs := collectSpecs()
	if r.processDeployCapable() {
		specs.capabilities = append(specs.capabilities, "process-deploy")
	}
	if r.appDeployCapable(ctx) {
		specs.capabilities = append(specs.capabilities, "app-deploy")
	}
	specs.dockerAvailable, specs.dockerVersion, specs.dockerAPIVersion, specs.dockerOS =
		r.dockerFacts(ctx)
	sampler := &sampler{}
	primeTelemetry(sampler)

	diskInterval := telemetryDiskInterval
	if runtime.GOOS == "windows" {
		diskInterval = telemetryDiskWindows
	}

	disks, diskIO := collectDiskSnapshot()

	// 对齐到整秒，便于控制面按 15s 边界落库。
	select {
	case <-ctx.Done():
		return ctx.Err()
	case <-time.After(time.Until(time.Now().Truncate(time.Second).Add(time.Second))):
	}

	sampleTicker := time.NewTicker(time.Second)
	defer sampleTicker.Stop()

	batchTicker := time.NewTicker(telemetryBatchInterval)
	defer batchTicker.Stop()

	diskTicker := time.NewTicker(diskInterval)
	defer diskTicker.Stop()

	for {
		select {
		case <-ctx.Done():
			return ctx.Err()

		case <-sampleTicker.C:
			sample, err := collectSample(sampler, disks, diskIO)
			if err != nil {
				r.setTelemetryError(err)
				continue
			}

			r.telemetry.add(sample)

		case <-diskTicker.C:
			nextDisks, nextIO := collectDiskSnapshot()
			disks, diskIO = nextDisks, nextIO

		case <-batchTicker.C:
			samples := r.telemetry.snapshot()
			if len(samples) == 0 {
				continue
			}

			batch := buildBatch(r.cfg.ServerID, specs, samples, r.cfg.FilesRoots, r.telemetryError())
			rpcCtx, cancel := context.WithTimeout(ctx, 8*time.Second)
			_, err := client.ReportTelemetry(rpcCtx, batch)
			cancel()

			if err != nil {
				r.setTelemetryError(err)
				continue
			}

			r.telemetry.dropSent(samples)
			r.clearTelemetryError()

			renewed, err := r.maybeRenew(ctx, client)
			if err != nil {
				log.Printf("证书续期失败: %v", err)
			} else if renewed {
				return nil
			}
		}
	}
}

func buildBatch(
	serverID string,
	specs hostSpecs,
	samples []*agentv1.TelemetrySample,
	filesRoots []string,
	lastError string,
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
		ReportIntervalSeconds: uint32(telemetryBatchInterval / time.Second),
		LastError:             lastError,
		Samples:               samples,
		FilesRoots:            filesRoots,
		DockerAvailable:       specs.dockerAvailable,
		DockerVersion:         specs.dockerVersion,
		DockerApiVersion:      specs.dockerAPIVersion,
		DockerOs:              specs.dockerOS,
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
