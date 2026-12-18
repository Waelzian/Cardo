package serveragent

import (
	"context"
	"encoding/json"
	"fmt"
	"runtime"
	"strings"
	"time"

	"cardo-agent/internal/dockerapi"
	agentv1 "cardo-agent/internal/proto/agentv1"
)

const (
	containerOpsTimeout     = 5 * time.Minute
	containerOpsLongTimeout = 20 * time.Minute
)

type imageTagPayload struct {
	Source string `json:"source"`
	Target string `json:"target"`
}

type containerRemovePayload struct {
	Force         bool `json:"force"`
	RemoveVolumes bool `json:"removeVolumes"`
}

type containerStopPayload struct {
	TimeoutSeconds int `json:"timeoutSeconds"`
}

type networkMemberPayload struct {
	ContainerId string `json:"containerId"`
}

type stackRemovePayload struct {
	PurgeVolumes bool `json:"purgeVolumes"`
}

type sidecarRemovePayload struct {
	RemoveVolume bool `json:"removeVolume"`
}

// handleContainerOps 执行容器工作台操作；结果统一 JSON 回传，Windows 一律 not_supported。
func (s *controlSession) handleContainerOps(request *agentv1.ContainerOpsRequest) {
	result := &agentv1.ContainerOpsResult{RequestId: request.RequestId}

	if runtime.GOOS == "windows" {
		result.ErrorCode = "not_supported"
		result.Error = "Windows 节点不支持容器工作台。"
		s.finishContainerOps(result)
		return
	}

	if s.state.isReadOnly() && !isContainerReadOperation(request.Operation) {
		result.ErrorCode = "read_only"
		result.Error = "服务器处于只读模式，禁止容器写操作。"
		s.finishContainerOps(result)
		return
	}

	client, err := s.runner.ensureDocker(s.ctx)
	if err != nil {
		result.ErrorCode = "docker_unavailable"
		result.Error = err.Error()
		s.finishContainerOps(result)
		return
	}

	timeout := containerOpsTimeout
	if request.Operation == "image.pull" || request.Operation == "stack.deploy" || request.Operation == "stack.remove" {
		timeout = containerOpsLongTimeout
	}

	ctx, cancel := context.WithTimeout(s.ctx, timeout)
	defer cancel()

	payload, err := s.runContainerOperation(ctx, client, request)
	if err != nil {
		result.ErrorCode = classifyContainerOpsError(err)
		result.Error = truncate(err.Error(), 2000)
		s.finishContainerOps(result)
		return
	}

	encoded, encodeErr := json.Marshal(payload)
	if encodeErr != nil {
		result.ErrorCode = "internal"
		result.Error = "序列化结果失败: " + encodeErr.Error()
		s.finishContainerOps(result)
		return
	}

	result.Success = true
	result.ResultJson = string(encoded)
	s.finishContainerOps(result)
}

func isContainerReadOperation(operation string) bool {
	switch operation {
	case "container.list", "container.inspect", "container.stats",
		"image.list", "volume.list", "network.list", "stack.list", "stack.validate":
		return true
	default:
		return false
	}
}

func (s *controlSession) finishContainerOps(result *agentv1.ContainerOpsResult) {
	s.enqueue(&agentv1.AgentMessage{
		ServerId:   s.cfg.ServerID,
		SentAtUnix: time.Now().Unix(),
		Payload:    &agentv1.AgentMessage_ContainerOpsResult{ContainerOpsResult: result},
	})
}

func (s *controlSession) runContainerOperation(
	ctx context.Context,
	client *dockerapi.Client,
	request *agentv1.ContainerOpsRequest,
) (any, error) {
	target := request.Target

	switch request.Operation {
	case "container.list":
		return client.ListWorkspace(ctx)

	case "container.inspect":
		return client.InspectDetail(ctx, target)

	case "container.stats":
		return client.Stats(ctx, target)

	case "container.start":
		return operationResult("容器已启动", target), client.StartContainer(ctx, target)

	case "container.stop":
		timeout := 10
		if payload := decodePayload[containerStopPayload](request.PayloadJson); payload != nil && payload.TimeoutSeconds > 0 {
			timeout = payload.TimeoutSeconds
		}
		return operationResult("容器已停止", target), client.StopContainer(ctx, target, timeout)

	case "container.restart":
		return operationResult("容器已重启", target), client.RestartContainer(ctx, target, 10)

	case "container.pause":
		return operationResult("容器已暂停", target), client.PauseContainer(ctx, target)

	case "container.unpause":
		return operationResult("容器已恢复", target), client.UnpauseContainer(ctx, target)

	case "container.remove":
		payload := decodePayload[containerRemovePayload](request.PayloadJson)
		force := true
		removeVolumes := false
		if payload != nil {
			force = payload.Force
			removeVolumes = payload.RemoveVolumes
		}
		return operationResult("容器已删除", target), client.RemoveContainerWithVolumes(ctx, target, force, removeVolumes)

	case "image.list":
		return client.ListImages(ctx)

	case "image.pull":
		payload := decodePayload[dockerapi.CreateImagePullRequest](request.PayloadJson)
		if payload == nil || payload.Reference == "" {
			payload = &dockerapi.CreateImagePullRequest{Reference: target}
		}
		return client.PullImage(ctx, *payload)

	case "image.tag":
		payload := decodePayload[imageTagPayload](request.PayloadJson)
		if payload == nil {
			return nil, fmt.Errorf("invalid_request: 缺少镜像标记参数")
		}
		source := payload.Source
		if source == "" {
			source = target
		}
		return client.TagImage(ctx, source, payload.Target)

	case "image.remove":
		return client.RemoveImage(ctx, target, true)

	case "image.prune":
		return client.PruneImages(ctx)

	case "volume.list":
		return client.ListVolumes(ctx)

	case "volume.create":
		payload := decodePayload[dockerapi.CreateVolumeRequest](request.PayloadJson)
		if payload == nil || payload.Name == "" {
			payload = &dockerapi.CreateVolumeRequest{Name: target}
		}
		return client.CreateVolume(ctx, *payload)

	case "volume.remove":
		return operationResult("卷已删除", target), client.RemoveVolume(ctx, target)

	case "volume.prune":
		return client.PruneVolumes(ctx)

	case "network.list":
		return client.ListNetworks(ctx)

	case "network.create":
		payload := decodePayload[dockerapi.CreateNetworkRequest](request.PayloadJson)
		if payload == nil || payload.Name == "" {
			payload = &dockerapi.CreateNetworkRequest{Name: target}
		}
		return client.CreateNetwork(ctx, *payload)

	case "network.attach":
		payload := decodePayload[networkMemberPayload](request.PayloadJson)
		if payload == nil || payload.ContainerId == "" {
			return nil, fmt.Errorf("invalid_request: 缺少容器标识")
		}
		return operationResult("容器已加入网络", target), client.AttachNetwork(ctx, target, payload.ContainerId)

	case "network.detach":
		payload := decodePayload[networkMemberPayload](request.PayloadJson)
		if payload == nil || payload.ContainerId == "" {
			return nil, fmt.Errorf("invalid_request: 缺少容器标识")
		}
		return operationResult("容器已移出网络", target), client.DisconnectNetwork(ctx, target, payload.ContainerId, true)

	case "network.remove":
		return operationResult("网络已删除", target), client.RemoveNetwork(ctx, target)

	case "network.prune":
		return client.PruneNetworks(ctx)

	case "stack.list":
		return client.ListStacks(ctx)

	case "stack.validate":
		payload := decodeStackPayload(request.PayloadJson)
		warnings, err := dockerapi.ValidateCompose(payload.Yaml)
		if err != nil {
			return nil, err
		}
		return map[string]any{"warnings": warnings}, nil

	case "stack.deploy":
		payload := decodeStackPayload(request.PayloadJson)
		return client.DeployStack(ctx, target, payload)

	case "stack.stop":
		return client.StopStack(ctx, target)

	case "stack.start":
		return client.StartStack(ctx, target)

	case "stack.remove":
		payload := decodePayload[stackRemovePayload](request.PayloadJson)
		purge := payload != nil && payload.PurgeVolumes
		return client.RemoveStack(ctx, target, purge)

	case "gateway.sidecar.ensure":
		payload := decodePayload[dockerapi.GatewaySidecarOptions](request.PayloadJson)
		if payload == nil {
			return nil, fmt.Errorf("invalid_request: 缺少 sidecar 创建参数")
		}
		if payload.ContainerName == "" {
			payload.ContainerName = target
		}
		return client.EnsureGatewaySidecar(ctx, *payload)

	case "gateway.sidecar.remove":
		payload := decodePayload[sidecarRemovePayload](request.PayloadJson)
		removeVol := payload != nil && payload.RemoveVolume
		return operationResult("sidecar 已清理", target), client.RemoveGatewaySidecar(ctx, target, removeVol)

	default:
		return nil, fmt.Errorf("invalid_request: 不支持的操作 %s", request.Operation)
	}
}

func decodeStackPayload(payload string) dockerapi.StackDeployRequest {
	if value := decodePayload[dockerapi.StackDeployRequest](payload); value != nil {
		return *value
	}
	return dockerapi.StackDeployRequest{}
}

type simpleResult struct {
	Message string `json:"message"`
	Target  string `json:"target"`
}

func operationResult(message, target string) simpleResult {
	return simpleResult{Message: message, Target: target}
}

func decodePayload[T any](payload string) *T {
	if payload == "" {
		return nil
	}

	var value T
	if err := json.Unmarshal([]byte(payload), &value); err != nil {
		return nil
	}
	return &value
}

func classifyContainerOpsError(err error) string {
	message := err.Error()

	switch {
	case strings.Contains(message, "not_supported"):
		return "not_supported"
	case strings.Contains(message, "docker_unavailable"):
		return "docker_unavailable"
	case strings.Contains(message, "invalid_request"),
		strings.Contains(message, "compose_invalid"),
		strings.Contains(message, "不合法"),
		strings.Contains(message, "缺少"):
		return "invalid_request"
	case strings.Contains(message, "not found"),
		strings.Contains(message, "No such"),
		strings.Contains(message, "no such"):
		return "not_found"
	case strings.Contains(message, "address already in use"),
		strings.Contains(message, "port is already allocated"):
		return "port_in_use"
	default:
		return "internal"
	}
}
