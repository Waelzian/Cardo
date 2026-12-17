//go:build linux

package serveragent

import (
	"context"
	"fmt"
	"os"
	"runtime"
	"sort"
	"strings"
	"syscall"
	"time"

	"github.com/shirou/gopsutil/v4/net"
	"github.com/shirou/gopsutil/v4/process"
)

const maxProcessEntries = 2000

// listHostProcesses 采集进程快照与监听端口；单个进程读取失败不影响整体。
func listHostProcesses(ctx context.Context, limit int, sortBy string) ([]processEntry, []listenPortEntry, bool, error) {
	limit = clamp(limit, 1, maxProcessEntries)

	processes, err := process.ProcessesWithContext(ctx)
	if err != nil {
		return nil, nil, false, fmt.Errorf("读取进程列表失败: %w", err)
	}

	cores := float64(runtime.NumCPU())
	names := make(map[int32]string, len(processes))
	result := make([]processEntry, 0, min(len(processes), limit))
	handles := make([]*process.Process, 0, len(processes))
	before := make([]float64, 0, len(processes))

	// 第一遍采集静态字段与起始 CPU 时间；200ms 后再采一次算瞬时占用，
	// 避免把「进程生命周期平均 CPU」当成当前负载。
	windowStart := time.Now()

	for _, item := range processes {
		select {
		case <-ctx.Done():
			return nil, nil, false, ctx.Err()
		default:
		}

		entry := processEntry{PID: item.Pid}
		entry.Name, _ = item.NameWithContext(ctx)
		names[item.Pid] = entry.Name
		entry.ParentPID, _ = item.PpidWithContext(ctx)
		entry.User, _ = item.UsernameWithContext(ctx)
		entry.Command, _ = item.CmdlineWithContext(ctx)

		if states, err := item.StatusWithContext(ctx); err == nil {
			entry.State = strings.Join(states, ",")
		}

		if memory, err := item.MemoryInfoWithContext(ctx); err == nil && memory != nil {
			entry.MemoryBytes = memory.RSS
		}

		total := -1.0
		if times, err := item.TimesWithContext(ctx); err == nil && times != nil {
			total = times.Total()
		}

		result = append(result, entry)
		handles = append(handles, item)
		before = append(before, total)
	}

	select {
	case <-ctx.Done():
		return nil, nil, false, ctx.Err()
	case <-time.After(200 * time.Millisecond):
	}

	elapsed := time.Since(windowStart).Seconds()
	if elapsed > 0 {
		for index, item := range handles {
			if before[index] < 0 {
				continue
			}

			times, err := item.TimesWithContext(ctx)
			if err != nil || times == nil {
				continue
			}

			percent := 100 * (times.Total() - before[index]) / elapsed
			result[index].CPUPercent = clampFloat(percent, 0, cores*100)
		}
	}

	truncated := len(result) > limit
	if sortBy == "memory" {
		sort.Slice(result, func(left, right int) bool {
			return result[left].MemoryBytes > result[right].MemoryBytes
		})
	} else {
		sort.Slice(result, func(left, right int) bool {
			return result[left].CPUPercent > result[right].CPUPercent
		})
	}

	if len(result) > limit {
		result = result[:limit]
	}

	ports := listListenPorts(ctx, names)
	return result, ports, truncated, nil
}

func listListenPorts(ctx context.Context, names map[int32]string) []listenPortEntry {
	ports := make([]listenPortEntry, 0, 32)

	for _, kind := range []string{"inet", "inet6"} {
		connections, err := net.ConnectionsWithContext(ctx, kind)
		if err != nil {
			continue
		}

		for _, connection := range connections {
			isUdp := connection.Type == syscall.SOCK_DGRAM
			if !isUdp && !strings.EqualFold(connection.Status, "LISTEN") {
				continue
			}

			protocol := "tcp"
			if isUdp {
				protocol = "udp"
			}
			if kind == "inet6" {
				protocol += "6"
			}

			state := connection.Status
			if isUdp && (state == "" || strings.EqualFold(state, "NONE")) {
				state = "LISTEN"
			}

			ports = append(ports, listenPortEntry{
				Protocol:    protocol,
				Address:     connection.Laddr.IP,
				Port:        int32(connection.Laddr.Port),
				State:       state,
				PID:         int32(connection.Pid),
				ProcessName: names[int32(connection.Pid)],
			})
		}
	}

	sort.Slice(ports, func(left, right int) bool {
		if ports[left].Port == ports[right].Port {
			return ports[left].Protocol < ports[right].Protocol
		}
		return ports[left].Port < ports[right].Port
	})

	return ports
}

// signalProcess 只允许四个常用信号，并拒绝 PID 1 与代理自身。
func signalProcess(pid int32, signalName string) error {
	if pid <= 1 {
		return fmt.Errorf("禁止向 PID 1 发送信号")
	}

	if pid == int32(os.Getpid()) {
		return fmt.Errorf("禁止向代理自身发送信号")
	}

	signals := map[string]syscall.Signal{
		"SIGTERM": syscall.SIGTERM,
		"SIGKILL": syscall.SIGKILL,
		"SIGHUP":  syscall.SIGHUP,
		"SIGINT":  syscall.SIGINT,
	}

	signal, ok := signals[strings.ToUpper(strings.TrimSpace(signalName))]
	if !ok {
		return fmt.Errorf("不支持的信号: %s", signalName)
	}

	if err := syscall.Kill(int(pid), signal); err != nil {
		return fmt.Errorf("向 PID %d 发送 %s 失败: %w", pid, signalName, err)
	}

	return nil
}

func clampFloat(value, min, max float64) float64 {
	if value < min {
		return min
	}
	if value > max {
		return max
	}
	return value
}
