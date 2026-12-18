package dockerapi

import (
	"context"
	"fmt"
	"strings"

	"github.com/moby/moby/client"
)

// GatewaySidecarOptions 描述网关代理 sidecar 容器的创建参数。
type GatewaySidecarOptions struct {
	ContainerName   string `json:"containerName"`
	Image           string `json:"image"`
	PanelUrl        string `json:"panelUrl"`
	EnrollToken     string `json:"enrollToken"`
	AgentName       string `json:"agentName"`
	RuntimeKind     string `json:"runtimeKind"`
	TargetContainer string `json:"targetContainer"`
	StreamPortRange string `json:"streamPortRange"`
	ServerCertSha   string `json:"serverCertSha256"`
	InstanceId      string `json:"instanceId"`
}

type SidecarEnsureResult struct {
	ContainerName string `json:"containerName"`
	State         string `json:"state"`
	Message       string `json:"message"`
}

// EnsureGatewaySidecar 幂等创建并启动托管 APISIX 的 cardo-agent sidecar 容器。
func (c *Client) EnsureGatewaySidecar(ctx context.Context, opts GatewaySidecarOptions) (SidecarEnsureResult, error) {
	if err := validateSidecarName(opts.ContainerName); err != nil {
		return SidecarEnsureResult{}, err
	}
	if strings.TrimSpace(opts.Image) == "" || strings.TrimSpace(opts.TargetContainer) == "" {
		return SidecarEnsureResult{}, fmt.Errorf("invalid_request: 缺少 sidecar 镜像或目标容器名")
	}

	inspected, err := c.api.ContainerInspect(ctx, opts.ContainerName, client.ContainerInspectOptions{})
	if err == nil {
		if inspected.Container.State != nil && inspected.Container.State.Running {
			return SidecarEnsureResult{
				ContainerName: opts.ContainerName,
				State:         "already_running",
				Message:       "sidecar 容器已在运行",
			}, nil
		}
		if startErr := c.StartContainer(ctx, opts.ContainerName); startErr != nil {
			return SidecarEnsureResult{}, startErr
		}
		return SidecarEnsureResult{
			ContainerName: opts.ContainerName,
			State:         "started",
			Message:       "已启动既有 sidecar 容器",
		}, nil
	} else if !isNotFound(err) {
		return SidecarEnsureResult{}, fmt.Errorf("检查 sidecar 容器失败: %w", err)
	}

	if strings.TrimSpace(opts.PanelUrl) == "" || strings.TrimSpace(opts.EnrollToken) == "" {
		return SidecarEnsureResult{}, fmt.Errorf("invalid_request: 创建 sidecar 缺少入网地址或令牌")
	}

	volumeName := opts.ContainerName + "-data"
	if _, volErr := c.CreateVolume(ctx, CreateVolumeRequest{
		Name:   volumeName,
		Labels: map[string]string{"cardo.managed": "true", "cardo.role": "gateway-sidecar"},
	}); volErr != nil {
		return SidecarEnsureResult{}, volErr
	}

	runtimeKind := strings.TrimSpace(opts.RuntimeKind)
	if runtimeKind == "" {
		runtimeKind = "container.docker"
	}

	env := map[string]string{
		"CARDO_AUTO_ENROLL":         "1",
		"CARDO_ROLE":                "gateway",
		"CARDO_PANEL_URL":           opts.PanelUrl,
		"CARDO_ENROLL_TOKEN":        opts.EnrollToken,
		"CARDO_AGENT_NAME":          opts.AgentName,
		"CARDO_RUNTIME":             runtimeKind,
		"CARDO_CONTAINER":           opts.TargetContainer,
		"CARDO_GATEWAY_INSTANCE_ID": opts.InstanceId,
	}
	if strings.TrimSpace(opts.StreamPortRange) != "" {
		env["CARDO_STREAM_PORT_RANGE"] = strings.TrimSpace(opts.StreamPortRange)
	}
	if strings.TrimSpace(opts.ServerCertSha) != "" {
		env["CARDO_SERVER_CERT_SHA256"] = strings.TrimSpace(opts.ServerCertSha)
	}

	targetNet := c.resolveTargetNetwork(ctx, opts.TargetContainer)
	if targetNet != "" {
		env["CARDO_APISIX_ADMIN_URL"] = "http://" + opts.TargetContainer + ":9180"
		env["CARDO_APISIX_METRICS_URL"] = "http://" + opts.TargetContainer + ":9091"
	}

	spec := ContainerSpec{
		Name:    opts.ContainerName,
		Alias:   opts.ContainerName,
		Network: targetNet,
		Image:   strings.TrimSpace(opts.Image),
		Args:    []string{"run", "--auto-enroll", "--data-dir", "/var/lib/cardo-agent"},
		Env:     env,
		Volumes: []Mount{
			{Volume: volumeName, ContainerPath: "/var/lib/cardo-agent"},
		},
		Binds: []Mount{
			{BindSource: "/var/run/docker.sock", ContainerPath: "/var/run/docker.sock"},
		},
		Labels: map[string]string{
			"cardo.managed": "true",
			"cardo.role":    "gateway-sidecar",
			"cardo.target":  opts.TargetContainer,
		},
		ExtraHosts: []string{
			"host.docker.internal:host-gateway",
			"cardo-host:host-gateway",
		},
		RestartPolicy: "unless-stopped",
	}

	id, createErr := c.CreateContainer(ctx, spec)
	if createErr != nil {
		return SidecarEnsureResult{}, createErr
	}
	if startErr := c.StartContainer(ctx, id); startErr != nil {
		return SidecarEnsureResult{}, startErr
	}

	return SidecarEnsureResult{
		ContainerName: opts.ContainerName,
		State:         "created",
		Message:       "已创建并启动 sidecar 容器",
	}, nil
}

// RemoveGatewaySidecar 停止并移除网关代理 sidecar 容器；可选一并清理其数据卷。
func (c *Client) RemoveGatewaySidecar(ctx context.Context, containerName string, removeVolume bool) error {
	if err := validateSidecarName(containerName); err != nil {
		return err
	}

	if err := c.StopContainer(ctx, containerName, 10); err != nil {
		return err
	}
	if err := c.RemoveContainer(ctx, containerName); err != nil {
		return err
	}
	if removeVolume {
		_, err := c.api.VolumeRemove(ctx, containerName+"-data", client.VolumeRemoveOptions{Force: true})
		if err != nil && !isNotFound(err) {
			return fmt.Errorf("删除 sidecar 数据卷失败: %w", err)
		}
	}
	return nil
}

func validateSidecarName(name string) error {
	if !strings.HasPrefix(name, "cardo-app-") || !strings.HasSuffix(name, "-agent") || len(name) > 128 {
		return fmt.Errorf("invalid_request: 非法的 sidecar 容器名 %q", name)
	}
	return nil
}

func (c *Client) resolveTargetNetwork(ctx context.Context, targetContainer string) string {
	inspected, err := c.api.ContainerInspect(ctx, targetContainer, client.ContainerInspectOptions{})
	if err != nil || inspected.Container.NetworkSettings == nil {
		return ""
	}
	for name := range inspected.Container.NetworkSettings.Networks {
		if name != "" && name != "bridge" && name != "host" && name != "none" {
			return name
		}
	}
	return ""
}
