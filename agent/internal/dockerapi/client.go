// Package dockerapi 封装 Docker Engine API。Node Agent 只通过本包操作容器，
// 不调用 podman/docker CLI；Podman 通过 Docker 兼容 socket 同样适用。
package dockerapi

import (
	"context"
	"errors"
	"fmt"
	"io"
	"net/netip"
	"strings"
	"time"

	"github.com/moby/moby/api/types/container"
	"github.com/moby/moby/api/types/mount"
	"github.com/moby/moby/api/types/network"
	"github.com/moby/moby/api/types/system"
	"github.com/moby/moby/client"
)

type Client struct {
	api *client.Client
}

type Port struct {
	ContainerPort int
	HostPort      int
	Protocol      string
}

type Mount struct {
	Volume        string
	BindSource    string
	ContainerPath string
	ReadOnly      bool
}

type HealthCheck struct {
	Test        []string
	Interval    time.Duration
	Timeout     time.Duration
	StartPeriod time.Duration
	Retries     int
}

type ContainerSpec struct {
	Name        string
	Image       string
	Alias       string
	Network     string
	Command     []string
	Args        []string
	Env         map[string]string
	Ports       []Port
	Volumes     []Mount
	Binds       []Mount
	Labels      map[string]string
	NanoCPUs    int64
	Memory      int64
	HealthCheck *HealthCheck
}

type Container struct {
	ID      string
	Name    string
	Image   string
	State   string
	Health  string
	Labels  map[string]string
	Ports   []Port
	Volumes []string
	Started time.Time
}

func New(host string) (*Client, error) {
	opts := []client.Opt{client.WithAPIVersionNegotiation()}
	if strings.TrimSpace(host) != "" {
		opts = append(opts, client.WithHost(strings.TrimSpace(host)))
	} else {
		opts = append(opts, client.FromEnv)
	}

	api, err := client.NewClientWithOpts(opts...)
	if err != nil {
		return nil, fmt.Errorf("创建 Docker 客户端失败: %w", err)
	}

	return &Client{api: api}, nil
}

func (c *Client) Close() error { return c.api.Close() }

func (c *Client) Ping(ctx context.Context) error {
	_, err := c.api.Ping(ctx, client.PingOptions{})
	return err
}

func (c *Client) Info(ctx context.Context) (system.Info, error) {
	result, err := c.api.Info(ctx, client.InfoOptions{})
	return result.Info, err
}

func (c *Client) ServerVersion(ctx context.Context) (client.ServerVersionResult, error) {
	return c.api.ServerVersion(ctx, client.ServerVersionOptions{})
}

func (c *Client) EnsureImage(ctx context.Context, ref string) error {
	_, err := c.api.ImageInspect(ctx, ref)
	if err == nil {
		return nil
	}
	if !isNotFound(err) {
		return fmt.Errorf("读取镜像 %s 失败: %w", ref, err)
	}

	reader, err := c.api.ImagePull(ctx, ref, client.ImagePullOptions{})
	if err != nil {
		return fmt.Errorf("拉取镜像 %s 失败: %w", ref, err)
	}
	defer reader.Close()
	if _, err := io.Copy(io.Discard, reader); err != nil {
		return fmt.Errorf("拉取镜像 %s 中断: %w", ref, err)
	}
	return nil
}

func (c *Client) EnsureNetwork(ctx context.Context, name string) error {
	_, err := c.api.NetworkInspect(ctx, name, client.NetworkInspectOptions{})
	if err == nil {
		return nil
	}
	if !isNotFound(err) {
		return fmt.Errorf("读取网络 %s 失败: %w", name, err)
	}

	_, err = c.api.NetworkCreate(ctx, name, client.NetworkCreateOptions{
		Driver: "bridge",
		Labels: map[string]string{"cardo.app.managed": "true"},
	})
	if err != nil {
		return fmt.Errorf("创建网络 %s 失败: %w", name, err)
	}
	return nil
}

func (c *Client) EnsureVolume(ctx context.Context, name string) error {
	_, err := c.api.VolumeCreate(ctx, client.VolumeCreateOptions{
		Name:   name,
		Labels: map[string]string{"cardo.app.managed": "true"},
	})
	if err != nil {
		return fmt.Errorf("创建卷 %s 失败: %w", name, err)
	}
	return nil
}

func (c *Client) CreateContainer(ctx context.Context, spec ContainerSpec) (string, error) {
	exposed := network.PortSet{}
	bindings := network.PortMap{}
	for _, port := range spec.Ports {
		key, err := network.ParsePort(fmt.Sprintf("%d/%s", port.ContainerPort, port.Protocol))
		if err != nil {
			return "", fmt.Errorf("端口 %d/%s 不合法: %w", port.ContainerPort, port.Protocol, err)
		}
		exposed[key] = struct{}{}
		bindings[key] = append(bindings[key], network.PortBinding{
			HostIP:   netip.MustParseAddr("0.0.0.0"),
			HostPort: fmt.Sprintf("%d", port.HostPort),
		})
	}

	env := make([]string, 0, len(spec.Env))
	for key, value := range spec.Env {
		env = append(env, key+"="+value)
	}

	mounts := make([]mount.Mount, 0, len(spec.Volumes)+len(spec.Binds))
	for _, item := range spec.Volumes {
		mounts = append(mounts, mount.Mount{
			Type:     mount.TypeVolume,
			Source:   item.Volume,
			Target:   item.ContainerPath,
			ReadOnly: item.ReadOnly,
		})
	}
	for _, item := range spec.Binds {
		mounts = append(mounts, mount.Mount{
			Type:     mount.TypeBind,
			Source:   item.BindSource,
			Target:   item.ContainerPath,
			ReadOnly: item.ReadOnly,
		})
	}

	var health *container.HealthConfig
	if spec.HealthCheck != nil {
		test := append([]string{"CMD"}, spec.HealthCheck.Test...)
		health = &container.HealthConfig{
			Test:        test,
			Interval:    spec.HealthCheck.Interval,
			Timeout:     spec.HealthCheck.Timeout,
			StartPeriod: spec.HealthCheck.StartPeriod,
			Retries:     spec.HealthCheck.Retries,
		}
	}

	config := &container.Config{
		Image:        spec.Image,
		Env:          env,
		Labels:       spec.Labels,
		ExposedPorts: exposed,
		Healthcheck:  health,
	}
	if len(spec.Command) > 0 {
		config.Entrypoint = spec.Command
	}
	if len(spec.Args) > 0 {
		config.Cmd = spec.Args
	}

	hostConfig := &container.HostConfig{
		PortBindings: bindings,
		Mounts:       mounts,
		Resources: container.Resources{
			NanoCPUs: spec.NanoCPUs,
			Memory:   spec.Memory,
		},
		RestartPolicy: container.RestartPolicy{
			Name: container.RestartPolicyUnlessStopped,
		},
	}

	networking := &network.NetworkingConfig{
		EndpointsConfig: map[string]*network.EndpointSettings{
			spec.Network: {
				Aliases: []string{spec.Alias},
			},
		},
	}

	result, err := c.api.ContainerCreate(ctx, client.ContainerCreateOptions{
		Config:           config,
		HostConfig:       hostConfig,
		NetworkingConfig: networking,
		Name:             spec.Name,
	})
	if err != nil {
		return "", fmt.Errorf("创建容器 %s 失败: %w", spec.Name, err)
	}

	return result.ID, nil
}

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
