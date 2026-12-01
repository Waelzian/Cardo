package serveragent

import (
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"net/url"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"time"

	"cardo-agent/internal/agent"
	agentv1 "cardo-agent/internal/proto/agentv1"

	"github.com/shirou/gopsutil/v4/cpu"
	"github.com/shirou/gopsutil/v4/disk"
	"github.com/shirou/gopsutil/v4/host"
	"github.com/shirou/gopsutil/v4/load"
	"github.com/shirou/gopsutil/v4/mem"
	gnet "github.com/shirou/gopsutil/v4/net"
)

func collectSpecs() *agentv1.TelemetryReport {
	report := &agentv1.TelemetryReport{
		AgentVersion:     agent.Version,
		Os:               runtime.GOOS,
		Arch:             runtime.GOARCH,
		Capabilities:     []string{"telemetry", "certificate-renew", "session-control", "inventory", "terminal", "files"},
		HostInstance:     "",
		MemoryTotalBytes: 0,
	}

	if info, err := host.Info(); err == nil {
		report.Kernel = info.KernelVersion
		report.HostInstance = info.HostID
		if report.HostInstance == "" {
			report.HostInstance = info.Hostname
		}
	}

	if cores, err := cpu.Counts(true); err == nil {
		report.CpuCores = int32(cores)
	}

	if memory, err := mem.VirtualMemory(); err == nil {
		report.MemoryTotalBytes = int64(memory.Total)
	}

	return report
}

func buildReport(serverID string, specs *agentv1.TelemetryReport, sampler *sampler) *agentv1.TelemetryReport {
	report := &agentv1.TelemetryReport{
		ServerId:         serverID,
		AgentVersion:     specs.AgentVersion,
		Os:               specs.Os,
		Arch:             specs.Arch,
		Kernel:           specs.Kernel,
		CpuCores:         specs.CpuCores,
		MemoryTotalBytes: specs.MemoryTotalBytes,
		Capabilities:     specs.Capabilities,
		HostInstance:     specs.HostInstance,
	}

	if uptime, err := host.Uptime(); err == nil {
		report.UptimeSeconds = int64(uptime)
	}

	if percent, err := cpu.Percent(0, false); err == nil && len(percent) > 0 {
		report.CpuPercent = percent[0]
	}

	if memory, err := mem.VirtualMemory(); err == nil {
		report.MemoryUsedBytes = int64(memory.Used)
		report.MemoryTotalBytes = int64(memory.Total)
	}

	if average, err := load.Avg(); err == nil {
		report.Load_1M = average.Load1
	}

	report.NetRxBytesSec, report.NetTxBytesSec = sampler.rates()
	report.Disks = collectDisks()
	return report
}

type sampler struct {
	lastRx uint64
	lastTx uint64
	lastAt time.Time
}

func (s *sampler) rates() (float64, float64) {
	counters, err := gnet.IOCounters(false)
	now := time.Now()

	var rx, tx uint64
	if err == nil && len(counters) > 0 {
		rx = counters[0].BytesRecv
		tx = counters[0].BytesSent
	}

	var rxRate, txRate float64
	if !s.lastAt.IsZero() {
		seconds := now.Sub(s.lastAt).Seconds()
		if seconds > 0 {
			if rx >= s.lastRx {
				rxRate = float64(rx-s.lastRx) / seconds
			}
			if tx >= s.lastTx {
				txRate = float64(tx-s.lastTx) / seconds
			}
		}
	}

	s.lastRx, s.lastTx, s.lastAt = rx, tx, now
	return rxRate, txRate
}

func collectDisks() []*agentv1.DiskUsage {
	partitions, err := disk.Partitions(false)
	if err != nil {
		return nil
	}

	usages := make([]*agentv1.DiskUsage, 0, len(partitions))
	for _, partition := range partitions {
		usage, err := disk.Usage(partition.Mountpoint)
		if err != nil {
			continue
		}

		usages = append(usages, &agentv1.DiskUsage{
			Mount:      partition.Mountpoint,
			Device:     partition.Device,
			TotalBytes: int64(usage.Total),
			UsedBytes:  int64(usage.Used),
		})

		if len(usages) >= 16 {
			break
		}
	}

	return usages
}

func grpcTarget(panelURL string) (string, error) {
	parsed, err := url.Parse(panelURL)
	if err != nil || parsed.Host == "" {
		return "", fmt.Errorf("面板地址不合法: %s", panelURL)
	}

	return parsed.Host, nil
}

func writeFileAtomic(path string, data []byte) error {
	dir := filepath.Dir(path)
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return err
	}

	temp, err := os.CreateTemp(dir, ".tmp-*")
	if err != nil {
		return err
	}
	tempName := temp.Name()

	if _, err := temp.Write(data); err != nil {
		temp.Close()
		os.Remove(tempName)
		return err
	}
	if err := temp.Close(); err != nil {
		os.Remove(tempName)
		return err
	}
	if err := os.Chmod(tempName, 0o600); err != nil {
		os.Remove(tempName)
		return err
	}

	return os.Rename(tempName, path)
}

func normalizeFingerprint(value string) ([]byte, error) {
	cleaned := strings.ToLower(strings.TrimSpace(value))
	cleaned = strings.ReplaceAll(cleaned, ":", "")
	cleaned = strings.ReplaceAll(cleaned, " ", "")

	decoded, err := hex.DecodeString(cleaned)
	if err != nil || len(decoded) != sha256.Size {
		return nil, fmt.Errorf("服务器证书指纹必须是 SHA-256 hex")
	}

	return decoded, nil
}
