package dockerapi

import (
	"context"
	"errors"
	"fmt"
	"io"
	"strings"
	"time"

	"github.com/moby/moby/api/types/network"
	"github.com/moby/moby/client"
)

// 容器/网络/卷的运行时操作与错误归类。

func (c *Client) StartContainer(ctx context.Context, id string) error {
	if _, err := c.api.ContainerStart(ctx, id, client.ContainerStartOptions{}); err != nil {
		return fmt.Errorf("启动容器失败: %w", err)
	}
	return nil
}

func (c *Client) ConnectNetwork(ctx context.Context, containerID, networkName, alias string) error {
	_, err := c.api.NetworkConnect(ctx, networkName, client.NetworkConnectOptions{
		Container: containerID,
		EndpointConfig: &network.EndpointSettings{
			Aliases: []string{alias},
		},
	})
	if err != nil {
		return fmt.Errorf("连接共享网络 %s 失败: %w", networkName, err)
	}
	return nil
}

func (c *Client) StopContainer(ctx context.Context, id string, timeoutSeconds int) error {
	timeout := timeoutSeconds
	_, err := c.api.ContainerStop(ctx, id, client.ContainerStopOptions{Timeout: &timeout})
	if err != nil && !isNotFound(err) {
		return fmt.Errorf("停止容器失败: %w", err)
	}
	return nil
}

func (c *Client) RemoveContainer(ctx context.Context, id string) error {
	_, err := c.api.ContainerRemove(ctx, id, client.ContainerRemoveOptions{Force: true})
	if err != nil && !isNotFound(err) {
		return fmt.Errorf("删除容器失败: %w", err)
	}
	return nil
}

func (c *Client) ListByLabel(ctx context.Context, key, value string) ([]Container, error) {
	return c.list(ctx, client.Filters{}.Add("label", key+"="+value))
}

func (c *Client) ListAll(ctx context.Context) ([]Container, error) {
	return c.list(ctx, client.Filters{})
}

func (c *Client) list(ctx context.Context, filters client.Filters) ([]Container, error) {
	result, err := c.api.ContainerList(ctx, client.ContainerListOptions{
		All:     true,
		Filters: filters,
	})
	if err != nil {
		return nil, fmt.Errorf("列出容器失败: %w", err)
	}

	items := result.Items
	containers := make([]Container, 0, len(items))
	for _, item := range items {
		name := ""
		if len(item.Names) > 0 {
			name = strings.TrimPrefix(item.Names[0], "/")
		}

		ports := make([]Port, 0, len(item.Ports))
		for _, port := range item.Ports {
			ports = append(ports, Port{
				ContainerPort: int(port.PrivatePort),
				HostPort:      int(port.PublicPort),
				Protocol:      port.Type,
			})
		}

		containers = append(containers, Container{
			ID:     item.ID,
			Name:   name,
			Image:  item.Image,
			State:  string(item.State),
			Labels: item.Labels,
			Ports:  ports,
		})
	}

	return containers, nil
}

func (c *Client) Inspect(ctx context.Context, id string) (Container, error) {
	result, err := c.api.ContainerInspect(ctx, id, client.ContainerInspectOptions{})
	if err != nil {
		return Container{}, err
	}

	item := result.Container
	state := Container{
		ID:   item.ID,
		Name: strings.TrimPrefix(item.Name, "/"),
	}
	if item.State != nil {
		state.State = string(item.State.Status)
		if item.State.Health != nil {
			state.Health = string(item.State.Health.Status)
		}
		if started, err := time.Parse(time.RFC3339Nano, item.State.StartedAt); err == nil {
			state.Started = started
		}
	}
	if item.Config != nil {
		state.Image = item.Config.Image
		state.Labels = item.Config.Labels
	}
	for _, mountPoint := range item.Mounts {
		if mountPoint.Type == "volume" && mountPoint.Name != "" {
			state.Volumes = append(state.Volumes, mountPoint.Name)
		}
	}
	if item.NetworkSettings != nil {
		for networkName := range item.NetworkSettings.Networks {
			state.Networks = append(state.Networks, networkName)
		}
	}
	return state, nil
}

func (c *Client) Exec(ctx context.Context, id string, command []string, timeout time.Duration) (string, int, error) {
	execCtx, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()

	created, err := c.api.ExecCreate(execCtx, id, client.ExecCreateOptions{
		Cmd:          command,
		AttachStdout: true,
		AttachStderr: true,
	})
	if err != nil {
		return "", -1, fmt.Errorf("创建 exec 失败: %w", err)
	}

	attached, err := c.api.ExecAttach(execCtx, created.ID, client.ExecAttachOptions{})
	if err != nil {
		return "", -1, fmt.Errorf("执行 exec 失败: %w", err)
	}
	defer attached.Close()

	output, readErr := io.ReadAll(io.LimitReader(attached.Reader, 1<<20))
	inspect, inspectErr := c.api.ExecInspect(execCtx, created.ID, client.ExecInspectOptions{})
	if inspectErr != nil {
		return string(output), -1, fmt.Errorf("读取 exec 结果失败: %w", inspectErr)
	}
	if readErr != nil {
		return string(output), inspect.ExitCode, readErr
	}
	if inspect.ExitCode != 0 {
		return string(output), inspect.ExitCode, fmt.Errorf("命令退出码 %d", inspect.ExitCode)
	}
	return string(output), 0, nil
}

func (c *Client) RemoveVolume(ctx context.Context, name string) error {
	_, err := c.api.VolumeRemove(ctx, name, client.VolumeRemoveOptions{Force: true})
	if err != nil && !isNotFound(err) && !errors.Is(err, context.Canceled) {
		return fmt.Errorf("删除卷 %s 失败: %w", name, err)
	}
	return nil
}

func (c *Client) RemoveNetwork(ctx context.Context, name string) error {
	_, err := c.api.NetworkRemove(ctx, name, client.NetworkRemoveOptions{})
	if err != nil && !isNotFound(err) && !errors.Is(err, context.Canceled) {
		return fmt.Errorf("删除网络 %s 失败: %w", name, err)
	}
	return nil
}

func isNotFound(err error) bool {
	var notFound interface{ NotFound() }
	if errors.As(err, &notFound) {
		return true
	}

	// Podman 的 Docker 兼容层返回普通 daemon 错误字符串，没有 NotFound 标记。
	message := strings.ToLower(err.Error())
	return strings.Contains(message, "not found") || strings.Contains(message, "no such")
}
