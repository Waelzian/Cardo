package serveragent

import (
	"fmt"
	"strings"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"

	"github.com/shirou/gopsutil/v4/cpu"
	"github.com/shirou/gopsutil/v4/disk"
	"github.com/shirou/gopsutil/v4/host"
	"github.com/shirou/gopsutil/v4/load"
	"github.com/shirou/gopsutil/v4/mem"
	gnet "github.com/shirou/gopsutil/v4/net"
	"github.com/shirou/gopsutil/v4/process"
)

type sampler struct {
	lastRx uint64
	lastTx uint64
	lastAt time.Time
}

// primeTelemetry 建立 CPU 与网卡的第一个基线，避免启动或重连后的首点报 0。
func primeTelemetry(s *sampler) {
	_, _ = cpu.Percent(0, false)
	s.rates()
}

func (s *sampler) rates() (float64, float64) {
	counters, err := gnet.IOCounters(false)
	if err != nil || len(counters) == 0 {
		// 读取失败保持旧基线，避免下次成功时把累计值当成一轮增量制造尖峰。
		return 0, 0
	}
	now := time.Now()
	rx := counters[0].BytesRecv
	tx := counters[0].BytesSent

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

// collectSample 采集 1s 指标；磁盘与磁盘 IO 由调用方按 15s/30s 缓存后传入。
func collectSample(
	sampler *sampler,
	disks []*agentv1.DiskUsage,
	diskIO diskCounters,
) (*agentv1.TelemetrySample, error) {
	sample := &agentv1.TelemetrySample{
		SampledAtUnixMs:  time.Now().UnixMilli(),
		Disks:            disks,
		DiskIoReadBytes:  diskIO.read,
		DiskIoWriteBytes: diskIO.write,
	}

	percent, err := cpu.Percent(0, false)
	if err != nil || len(percent) == 0 {
		return nil, fmt.Errorf("采集 CPU 失败: %w", err)
	}
	sample.CpuUsedPercent = percent[0]

	memory, err := mem.VirtualMemory()
	if err != nil {
		return nil, fmt.Errorf("采集内存失败: %w", err)
	}
	sample.MemoryUsedBytes = memory.Used
	sample.MemoryAvailableBytes = memory.Available

	if swap, err := mem.SwapMemory(); err == nil {
		sample.SwapUsedBytes = swap.Used
	}

	if average, err := load.Avg(); err == nil {
		sample.Load1 = average.Load1
		sample.Load5 = average.Load5
		sample.Load15 = average.Load15
	}

	sample.NetRxBytesSec, sample.NetTxBytesSec = sampler.rates()
	sample.Networks = collectNetworks()

	if uptime, err := host.Uptime(); err == nil {
		sample.UptimeSeconds = uptime
	}

	if pids, err := process.Pids(); err == nil {
		sample.ProcessCount = uint32(len(pids))
	}

	return sample, nil
}

type diskCounters struct {
	read  uint64
	write uint64
}

// 只展示真实存储；容器与 Linux 主机上的伪文件系统、绑定挂载对运维没有意义。
var realFilesystems = map[string]bool{
	"ext2": true, "ext3": true, "ext4": true, "xfs": true, "btrfs": true,
	"zfs": true, "f2fs": true, "vfat": true, "ntfs": true, "ntfs3": true,
	"exfat": true, "overlay": true, "apfs": true, "hfs": true, "hfsplus": true,
	"ufs": true, "nfs": true, "nfs4": true, "cifs": true, "smbfs": true,
}

func collectDiskSnapshot() ([]*agentv1.DiskUsage, diskCounters) {
	var io diskCounters

	if counters, err := disk.IOCounters(); err == nil {
		for _, counter := range counters {
			io.read += counter.ReadBytes
			io.write += counter.WriteBytes
		}
	}

	partitions, err := disk.Partitions(true)
	if err != nil {
		return nil, io
	}

	usages := make([]*agentv1.DiskUsage, 0, len(partitions))
	for _, partition := range partitions {
		if !realFilesystems[strings.ToLower(partition.Fstype)] {
			continue
		}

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

	return usages, io
}

func collectNetworks() map[string]*agentv1.NetworkCounters {
	counters, err := gnet.IOCounters(true)
	if err != nil {
		return nil
	}

	networks := make(map[string]*agentv1.NetworkCounters, len(counters))
	for _, counter := range counters {
		networks[counter.Name] = &agentv1.NetworkCounters{
			RxBytes: counter.BytesRecv,
			TxBytes: counter.BytesSent,
		}
	}

	return networks
}
