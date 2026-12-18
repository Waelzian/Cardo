// Package dockerapi 封装 Docker Engine API。Node Agent 只通过本包操作容器，
// 不调用 podman/docker CLI；Podman 通过 Docker 兼容 socket 同样适用。
package dockerapi

import (
	"context"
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
	HostIP        string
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
	Name          string
	Image         string
	Alias         string
	Network       string
	Command       []string
	Args          []string
	Env           map[string]string
	Ports         []Port
	Volumes       []Mount
	Binds         []Mount
	Labels        map[string]string
	NanoCPUs      int64
	Memory        int64
	ShmSize       int64
	PidsLimit     int64
	LogMaxSize    string
	LogMaxFile    string
	HealthCheck   *HealthCheck
	RestartPolicy string
	NetworkMode   string
	ExtraHosts    []string
	WorkingDir    string
	User          string
	ReadOnlyRoot  bool
	Tty           bool
	OpenStdin     bool
	Ulimits       []UlimitSpec
}

// UlimitSpec 是容器进程资源上限；Soft 为 0 时沿用 Docker 默认。
type UlimitSpec struct {
	Name string
	Soft int64
	Hard int64
}

type Container struct {
	ID       string
	Name     string
	Image    string
	State    string
	Health   string
	Labels   map[string]string
	Ports    []Port
	Volumes  []string
	Networks []string
	Started  time.Time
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

// EnsureImageWithAuth 在镜像不存在时带私有仓库凭据拉取；凭据只在本次请求使用。
func (c *Client) EnsureImageWithAuth(ctx context.Context, ref string, auth *RegistryAuth) error {
	if auth == nil || auth.Username == "" {
		return c.EnsureImage(ctx, ref)
	}

	if _, err := c.api.ImageInspect(ctx, ref); err == nil {
		return nil
	} else if !isNotFound(err) {
		return fmt.Errorf("读取镜像 %s 失败: %w", ref, err)
	}

	_, err := c.PullImage(ctx, CreateImagePullRequest{Reference: ref, Registry: auth})
	return err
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
		hostAddr := netip.MustParseAddr("0.0.0.0")
		if trimmed := strings.TrimSpace(port.HostIP); trimmed != "" {
			parsed, err := netip.ParseAddr(trimmed)
			if err != nil {
				return "", fmt.Errorf("宿主监听地址 %q 不合法: %w", port.HostIP, err)
			}
			hostAddr = parsed
		}
		exposed[key] = struct{}{}
		bindings[key] = append(bindings[key], network.PortBinding{
			HostIP:   hostAddr,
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
		test := append([]string(nil), spec.HealthCheck.Test...)
		if len(test) == 0 || (test[0] != "CMD" && test[0] != "CMD-SHELL" && test[0] != "NONE") {
			test = append([]string{"CMD"}, test...)
		}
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
		WorkingDir:   spec.WorkingDir,
		User:         spec.User,
		Tty:          spec.Tty,
		OpenStdin:    spec.OpenStdin,
	}
	if len(spec.Command) > 0 {
		config.Entrypoint = spec.Command
	}
	if len(spec.Args) > 0 {
		config.Cmd = spec.Args
	}

	ulimits := make([]*container.Ulimit, 0, len(spec.Ulimits))
	for _, item := range spec.Ulimits {
		if item.Name == "" {
			continue
		}
		ulimits = append(ulimits, &container.Ulimit{Name: item.Name, Soft: item.Soft, Hard: item.Hard})
	}

	pidsLimit := spec.PidsLimit
	if pidsLimit <= 0 {
		pidsLimit = 512
	}
	logMaxSize := strings.TrimSpace(spec.LogMaxSize)
	if logMaxSize == "" {
		logMaxSize = "20m"
	}
	logMaxFile := strings.TrimSpace(spec.LogMaxFile)
	if logMaxFile == "" {
		logMaxFile = "5"
	}

	hostConfig := &container.HostConfig{
		PortBindings:   bindings,
		Mounts:         mounts,
		ExtraHosts:     spec.ExtraHosts,
		ReadonlyRootfs: spec.ReadOnlyRoot,
		Resources: container.Resources{
			NanoCPUs:  spec.NanoCPUs,
			Memory:    spec.Memory,
			PidsLimit: &pidsLimit,
			Ulimits:   ulimits,
		},
		LogConfig: container.LogConfig{
			Type: "json-file",
			Config: map[string]string{
				"max-size": logMaxSize,
				"max-file": logMaxFile,
			},
		},
		RestartPolicy: container.RestartPolicy{
			Name: container.RestartPolicyUnlessStopped,
		},
	}

	switch spec.RestartPolicy {
	case "no", "never":
		hostConfig.RestartPolicy.Name = container.RestartPolicyDisabled
	case "always":
		hostConfig.RestartPolicy.Name = container.RestartPolicyAlways
	case "unless-stopped", "":
		hostConfig.RestartPolicy.Name = container.RestartPolicyUnlessStopped
	case "on-failure":
		hostConfig.RestartPolicy.Name = container.RestartPolicyOnFailure
	}

	if spec.NetworkMode != "" {
		hostConfig.NetworkMode = container.NetworkMode(spec.NetworkMode)
	}

	networking := &network.NetworkingConfig{
		EndpointsConfig: map[string]*network.EndpointSettings{
			spec.Network: {
				Aliases: []string{spec.Alias},
			},
		},
	}
	if spec.NetworkMode == "host" || spec.NetworkMode == "none" {
		// host/none 不走端点配置，否则 Docker 会拒绝。
		networking = &network.NetworkingConfig{}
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
