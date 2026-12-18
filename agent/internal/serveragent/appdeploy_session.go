package serveragent

import (
	"context"
	"encoding/json"
	"log"
	"strings"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
	"cardo-agent/internal/serveragent/appdeploy"
)

// maxAppPlanTimeout 是单次应用部署计划的执行上限；控制面下发更大值时按上限执行并记录。
const maxAppPlanTimeout = time.Hour

func (s *controlSession) handleApplyAppPlan(payload *agentv1.ApplyAppPlan) {
	if s.state.isReadOnly() {
		s.enqueue(&agentv1.AgentMessage{
			ServerId:   s.cfg.ServerID,
			SentAtUnix: time.Now().Unix(),
			Payload: &agentv1.AgentMessage_AppPlanResult{AppPlanResult: &agentv1.AppPlanResult{
				DeploymentId:   payload.DeploymentId,
				OperationId:    payload.OperationId,
				RevisionId:     payload.RevisionId,
				Action:         payload.Action,
				Success:        false,
				ErrorCode:      "read_only",
				ErrorMessage:   "服务器处于只读模式，禁止应用部署操作。",
				ObservedAtUnix: time.Now().Unix(),
			}},
		})
		return
	}

	unlock := s.runner.lockAppDeployment(payload.DeploymentId)
	defer unlock()

	result := appdeploy.Result{}
	var err error

	timeout := time.Duration(payload.TimeoutSeconds) * time.Second
	if timeout <= 0 {
		timeout = 30 * time.Minute
	} else if timeout > maxAppPlanTimeout {
		log.Printf("应用部署 %s 下发超时 %s 超过上限，按 %s 执行", payload.DeploymentId, timeout, maxAppPlanTimeout)
		timeout = maxAppPlanTimeout
	}

	ctx, cancel := context.WithTimeout(s.ctx, timeout)
	defer cancel()

	isApply := payload.Action == "" || payload.Action == "apply"
	if isApply && planRuntime(payload.PlanJson) == "process" {
		result, err = s.runner.ensureExecutor(s.ctx).Apply(ctx, payload.PlanJson)
	} else if isApply {
		executor, ensureErr := s.runner.ensureDockerExecutor(s.ctx)
		if ensureErr != nil {
			err = ensureErr
		} else {
			result, err = executor.Apply(ctx, payload.PlanJson)
		}
	} else {
		executor := s.runner.ensureExecutor(s.ctx)
		switch payload.Action {
		case "remove":
			result, err = executor.Remove(ctx, payload.DeploymentId, payload.PurgeVolumes)
		case "stop":
			result, err = executor.Stop(ctx, payload.DeploymentId)
		case "start":
			result, err = executor.Start(ctx, payload.DeploymentId)
		case "restart":
			result, err = executor.Restart(ctx, payload.DeploymentId)
		default:
			result, err = executor.Apply(ctx, payload.PlanJson)
		}
	}

	message := &agentv1.AppPlanResult{
		DeploymentId:   payload.DeploymentId,
		OperationId:    payload.OperationId,
		RevisionId:     payload.RevisionId,
		Action:         payload.Action,
		Success:        err == nil,
		ObservedAtUnix: time.Now().Unix(),
	}

	if err != nil {
		message.ErrorCode = classifyAppError(err)
		message.ErrorMessage = truncate(err.Error(), 1000)
	}

	for _, state := range result.Containers {
		message.Containers = append(message.Containers, &agentv1.AppContainerState{
			Name:          state.Name,
			ContainerId:   state.ID,
			State:         state.State,
			Health:        state.Health,
			Image:         state.Image,
			StartedAtUnix: state.StartedAt,
		})
	}

	for _, step := range result.Steps {
		message.Steps = append(message.Steps, &agentv1.AppStepResult{
			Sequence:        int32(step.Sequence),
			Phase:           step.Phase,
			Status:          step.Status,
			Message:         truncate(step.Message, 2000),
			StartedAtUnix:   step.StartedAt,
			CompletedAtUnix: step.CompletedAt,
		})
	}

	s.enqueue(&agentv1.AgentMessage{
		ServerId:   s.cfg.ServerID,
		SentAtUnix: time.Now().Unix(),
		Payload:    &agentv1.AgentMessage_AppPlanResult{AppPlanResult: message},
	})
}

func (s *controlSession) handleInspectAppDeployment(payload *agentv1.InspectAppDeployment) {
	response := &agentv1.AppInspectionResult{
		DeploymentId: payload.DeploymentId,
		RequestId:    payload.RequestId,
	}

	ctx, cancel := context.WithTimeout(s.ctx, 30*time.Second)
	result, inspectErr := s.runner.ensureExecutor(s.ctx).Inspect(ctx, payload.DeploymentId)
	cancel()
	if inspectErr != nil {
		response.Error = truncate(inspectErr.Error(), 1000)
	} else {
		response.Ok = true
		for _, state := range result.Containers {
			response.Containers = append(response.Containers, &agentv1.AppContainerState{
				Name:          state.Name,
				ContainerId:   state.ID,
				State:         state.State,
				Health:        state.Health,
				Image:         state.Image,
				StartedAtUnix: state.StartedAt,
			})
		}
	}

	s.enqueue(&agentv1.AgentMessage{
		ServerId:   s.cfg.ServerID,
		SentAtUnix: time.Now().Unix(),
		Payload:    &agentv1.AgentMessage_AppInspectionResult{AppInspectionResult: response},
	})
}

// planRuntime 读取计划运行时；缺省或解析失败按容器处理。
func planRuntime(planJSON string) string {
	var probe struct {
		Runtime string `json:"runtime"`
	}

	if err := json.Unmarshal([]byte(planJSON), &probe); err != nil {
		return "container"
	}

	if probe.Runtime == "process" {
		return "process"
	}

	return "container"
}

func classifyAppError(err error) string {
	message := err.Error()
	switch {
	case strings.HasPrefix(message, "plan_invalid"):
		return "plan_invalid"
	case strings.Contains(message, "port is already allocated"),
		strings.Contains(message, "address already in use"),
		strings.Contains(message, "port is already in use"):
		return "port_in_use"
	case strings.Contains(message, "拉取镜像"):
		return "image_pull_failed"
	case strings.Contains(message, "创建容器"):
		return "container_create_failed"
	case strings.Contains(message, "app_deploy_unsupported"):
		return "app_deploy_unsupported"
	case strings.Contains(message, "docker_unavailable"):
		return "docker_unavailable"
	default:
		return "deploy_failed"
	}
}

func truncate(value string, max int) string {
	if len(value) <= max {
		return value
	}
	return value[:max]
}
