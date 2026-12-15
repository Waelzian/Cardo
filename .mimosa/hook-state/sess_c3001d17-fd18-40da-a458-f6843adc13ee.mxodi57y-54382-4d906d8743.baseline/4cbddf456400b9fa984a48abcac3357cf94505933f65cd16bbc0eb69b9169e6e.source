package dockerapi

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"strings"
	"time"

	"github.com/moby/moby/api/types/container"
	"github.com/moby/moby/client"
)

const (
	stackLabel   = "com.docker.compose.project"
	serviceLabel = "com.docker.compose.service"
)

// ListWorkspace 返回工作台容器列表，附 Stack 与服务标签与健康状态。
func (c *Client) ListWorkspace(ctx context.Context) ([]ContainerListItem, error) {
	result, err := c.api.ContainerList(ctx, client.ContainerListOptions{All: true})
	if err != nil {
		return nil, fmt.Errorf("列出容器失败: %w", err)
	}

	items := make([]ContainerListItem, 0, len(result.Items))
	for _, item := range result.Items {
		name := item.ID[:12]
		if len(item.Names) > 0 {
			name = strings.TrimPrefix(item.Names[0], "/")
		}

		ports := make([]PortBinding, 0, len(item.Ports))
		for _, port := range item.Ports {
			hostIP := ""
			if port.IP.IsValid() {
				hostIP = port.IP.String()
			}
			ports = append(ports, PortBinding{
				ContainerPort: int(port.PrivatePort),
				HostPort:      int(port.PublicPort),
				HostIp:        hostIP,
				Protocol:      port.Type,
			})
		}

		health := ""
		if item.Health != nil {
			health = string(item.Health.Status)
		}

		items = append(items, ContainerListItem{
			ID:      item.ID,
			Name:    name,
			Image:   item.Image,
			Command: item.Command,
			Created: item.Created,
			State:   string(item.State),
			Status:  item.Status,
			Health:  health,
			Ports:   ports,
			Labels:  item.Labels,
			Stack:   item.Labels[stackLabel],
			Service: item.Labels[serviceLabel],
		})
	}

	return items, nil
}

// InspectDetail 返回完整 Inspect 视图（环境变量、挂载、网络、端口、健康）。
func (c *Client) InspectDetail(ctx context.Context, id string) (ContainerDetail, error) {
	if id == "" {
		return ContainerDetail{}, fmt.Errorf("invalid_request: 缺少容器标识")
	}

	result, err := c.api.ContainerInspect(ctx, id, client.ContainerInspectOptions{})
	if err != nil {
		return ContainerDetail{}, fmt.Errorf("读取容器详情失败: %w", err)
	}

	item := result.Container
	detail := ContainerDetail{
		ID:       item.ID,
		Name:     strings.TrimPrefix(item.Name, "/"),
		Image:    item.Image,
		Args:     item.Args,
		Ports:    []PortBinding{},
		Mounts:   []MountDetail{},
		Networks: []string{},
	}

	detail.CreatedAt = parseUnix(item.Created)
	if item.State != nil {
		detail.State = string(item.State.Status)
		detail.ExitCode = item.State.ExitCode
		detail.StartedAt = parseUnix(item.State.StartedAt)
		detail.FinishedAt = parseUnix(item.State.FinishedAt)
		if item.State.Health != nil {
			detail.Health = string(item.State.Health.Status)
		}
	}
	detail.RestartCount = item.RestartCount
	detail.LogPath = item.LogPath

	if item.Config != nil {
		detail.Env = append([]string(nil), item.Config.Env...)
		detail.Labels = item.Config.Labels
		detail.WorkingDir = item.Config.WorkingDir
		detail.User = item.Config.User
		detail.Entrypoint = append([]string(nil), item.Config.Entrypoint...)
		if len(item.Config.Cmd) > 0 {
			detail.Command = strings.Join(item.Config.Cmd, " ")
		}
	}

	if item.HostConfig != nil {
		detail.NetworkMode = string(item.HostConfig.NetworkMode)
		detail.RestartPolicy = string(item.HostConfig.RestartPolicy.Name)
		detail.MemoryLimit = item.HostConfig.Resources.Memory
		detail.CPUQuota = item.HostConfig.Resources.NanoCPUs

		for port, bindings := range item.HostConfig.PortBindings {
			for _, binding := range bindings {
				hostPort := 0
				fmt.Sscanf(binding.HostPort, "%d", &hostPort)
				detail.Ports = append(detail.Ports, PortBinding{
					ContainerPort: int(port.Num()),
					HostPort:      hostPort,
					HostIp:        binding.HostIP.String(),
					Protocol:      string(port.Proto()),
				})
			}
		}
	}

	for _, mount := range item.Mounts {
		detail.Mounts = append(detail.Mounts, MountDetail{
			Type:        string(mount.Type),
			Source:      mount.Source,
			Destination: mount.Destination,
			ReadOnly:    !mount.RW,
		})
	}

	if item.NetworkSettings != nil {
		for name := range item.NetworkSettings.Networks {
			detail.Networks = append(detail.Networks, name)
		}
	}

	return detail, nil
}

func parseUnix(value string) int64 {
	if value == "" || strings.HasPrefix(value, "0001") {
		return 0
	}
	parsed, err := time.Parse(time.RFC3339Nano, value)
	if err != nil {
		return 0
	}
	return parsed.Unix()
}

// Stats 读取单次资源快照；CPU 百分比按前后两次采样差值计算。
func (c *Client) Stats(ctx context.Context, id string) (ContainerStats, error) {
	if id == "" {
		return ContainerStats{}, fmt.Errorf("invalid_request: 缺少容器标识")
	}

	statsCtx, cancel := context.WithTimeout(ctx, 10*time.Second)
	defer cancel()

	result, err := c.api.ContainerStats(statsCtx, id, client.ContainerStatsOptions{})
	if err != nil {
		return ContainerStats{}, fmt.Errorf("读取容器资源占用失败: %w", err)
	}
	defer result.Body.Close()

	var raw container.StatsResponse
	if err := json.NewDecoder(io.LimitReader(result.Body, 4<<20)).Decode(&raw); err != nil {
		return ContainerStats{}, fmt.Errorf("解析容器资源占用失败: %w", err)
	}

	stats := ContainerStats{
		MemoryUsage: raw.MemoryStats.Usage,
		MemoryLimit: raw.MemoryStats.Limit,
		Pids:        raw.PidsStats.Current,
		SampledAt:   time.Now().Unix(),
	}

	if raw.MemoryStats.Limit > 0 {
		stats.MemoryPercent = float64(raw.MemoryStats.Usage) / float64(raw.MemoryStats.Limit) * 100
	}

	cpuDelta := float64(raw.CPUStats.CPUUsage.TotalUsage) - float64(raw.PreCPUStats.CPUUsage.TotalUsage)
	systemDelta := float64(raw.CPUStats.SystemUsage) - float64(raw.PreCPUStats.SystemUsage)
	onlineCPUs := float64(raw.CPUStats.OnlineCPUs)
	if onlineCPUs == 0 {
		onlineCPUs = float64(len(raw.CPUStats.CPUUsage.PercpuUsage))
	}
	if systemDelta > 0 && cpuDelta > 0 {
		stats.CPUPercent = cpuDelta / systemDelta * onlineCPUs * 100
	}

	for _, item := range raw.Networks {
		stats.NetworkRx += item.RxBytes
		stats.NetworkTx += item.TxBytes
	}

	for _, item := range raw.BlkioStats.IoServiceBytesRecursive {
		switch strings.ToLower(item.Op) {
		case "read":
			stats.BlockRead += item.Value
		case "write":
			stats.BlockWrite += item.Value
		}
	}

	return stats, nil
}

func (c *Client) PauseContainer(ctx context.Context, id string) error {
	if _, err := c.api.ContainerPause(ctx, id, client.ContainerPauseOptions{}); err != nil {
		return fmt.Errorf("暂停容器失败: %w", err)
	}
	return nil
}

func (c *Client) UnpauseContainer(ctx context.Context, id string) error {
	if _, err := c.api.ContainerUnpause(ctx, id, client.ContainerUnpauseOptions{}); err != nil {
		return fmt.Errorf("恢复容器失败: %w", err)
	}
	return nil
}

func (c *Client) RestartContainer(ctx context.Context, id string, timeoutSeconds int) error {
	timeout := timeoutSeconds
	_, err := c.api.ContainerRestart(ctx, id, client.ContainerRestartOptions{Timeout: &timeout})
	if err != nil && !isNotFound(err) {
		return fmt.Errorf("重启容器失败: %w", err)
	}
	return nil
}

// RemoveContainerWithVolumes 删除容器并可选清理匿名卷。
func (c *Client) RemoveContainerWithVolumes(ctx context.Context, id string, force, removeVolumes bool) error {
	_, err := c.api.ContainerRemove(ctx, id, client.ContainerRemoveOptions{
		Force:         force,
		RemoveVolumes: removeVolumes,
	})
	if err != nil && !isNotFound(err) {
		return fmt.Errorf("删除容器失败: %w", err)
	}
	return nil
}

// Logs 读取容器日志；follow=true 时保持流直到 ctx 取消。
func (c *Client) Logs(ctx context.Context, id string, tail int, follow bool) (io.ReadCloser, error) {
	if id == "" {
		return nil, fmt.Errorf("invalid_request: 缺少容器标识")
	}

	if tail <= 0 {
		tail = 200
	}

	reader, err := c.api.ContainerLogs(ctx, id, client.ContainerLogsOptions{
		ShowStdout: true,
		ShowStderr: true,
		Follow:     follow,
		Tail:       fmt.Sprintf("%d", tail),
		Timestamps: false,
	})
	if err != nil {
		return nil, fmt.Errorf("读取容器日志失败: %w", err)
	}
	return reader, nil
}

// ExecPTY 在容器内打开带 TTY 的交互进程，返回裸连接。
func (c *Client) ExecPTY(
	ctx context.Context,
	id string,
	command []string,
	user string,
	cols, rows int,
) (*ExecTerminal, error) {
	if id == "" || len(command) == 0 {
		return nil, fmt.Errorf("invalid_request: 缺少容器或命令")
	}

	created, err := c.api.ExecCreate(ctx, id, client.ExecCreateOptions{
		Cmd:          command,
		User:         user,
		TTY:          true,
		AttachStdin:  true,
		AttachStdout: true,
		AttachStderr: true,
		ConsoleSize:  client.ConsoleSize{Height: uint(rows), Width: uint(cols)},
	})
	if err != nil {
		return nil, fmt.Errorf("创建容器终端失败: %w", err)
	}

	attached, err := c.api.ExecAttach(ctx, created.ID, client.ExecAttachOptions{
		TTY:         true,
		ConsoleSize: client.ConsoleSize{Height: uint(rows), Width: uint(cols)},
	})
	if err != nil {
		return nil, fmt.Errorf("连接容器终端失败: %w", err)
	}

	return &ExecTerminal{api: c.api, id: created.ID, response: attached, closed: make(chan struct{})}, nil
}
