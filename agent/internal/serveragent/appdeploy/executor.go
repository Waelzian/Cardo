package appdeploy

import (
	"context"
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"time"

	"cardo-agent/internal/dockerapi"
)

const (
	deploymentLabel = "cardo.app.deployment"
	containerLabel  = "cardo.app.container"
	sharedNetwork   = "cardo-apps"
)

// Executor 在单个 Node 上执行应用计划；所有宿主路径都限制在 dataRoot 下。
type Executor struct {
	docker    *dockerapi.Client
	dataRoot  string
	source    ArtifactSource
	bindRoots []string
}

func New(docker *dockerapi.Client, dataRoot string, source ArtifactSource, bindRoots []string) *Executor {
	return &Executor{docker: docker, dataRoot: dataRoot, source: source, bindRoots: bindRoots}
}

type recorder struct {
	steps []Step
}

func (r *recorder) start(phase string) int {
	r.steps = append(r.steps, Step{
		Sequence:  len(r.steps) + 1,
		Phase:     phase,
		Status:    "running",
		StartedAt: time.Now().Unix(),
	})
	return len(r.steps) - 1
}

func (r *recorder) finish(index int, status, message string) {
	if index < 0 || index >= len(r.steps) {
		return
	}
	r.steps[index].Status = status
	r.steps[index].Message = message
	r.steps[index].CompletedAt = time.Now().Unix()
}

func (e *Executor) Apply(ctx context.Context, planJSON string) (Result, error) {
	rec := &recorder{}
	var plan Plan
	if err := json.Unmarshal([]byte(planJSON), &plan); err != nil {
		return Result{Steps: rec.steps}, fmt.Errorf("plan_invalid: %w", err)
	}

	step := rec.start("validate")
	if plan.ApiVersion != "cardo.dev/plan/v1" || plan.DeploymentID == "" {
		rec.finish(step, "failed", "计划版本或内容不合法")
		return Result{Steps: rec.steps}, fmt.Errorf("plan_invalid: 计划版本或内容不合法")
	}

	if plan.Runtime == "" {
		plan.Runtime = "container"
	}

	if plan.Runtime != "container" && plan.Runtime != "process" {
		rec.finish(step, "failed", "运行时类型不合法")
		return Result{Steps: rec.steps}, fmt.Errorf("plan_invalid: 运行时类型不合法")
	}

	if len(plan.Containers) == 0 && len(plan.Processes) == 0 {
		rec.finish(step, "failed", "计划缺少组件")
		return Result{Steps: rec.steps}, fmt.Errorf("plan_invalid: 计划缺少组件")
	}

	if plan.Runtime == "process" {
		rec.finish(step, "succeeded", "")
		if err := e.applyProcesses(ctx, &plan, rec); err != nil {
			states, _ := e.inspect(ctx, plan.DeploymentID)
			return Result{Containers: states, Steps: rec.steps}, err
		}

		states, err := e.inspect(ctx, plan.DeploymentID)
		return Result{Containers: states, Steps: rec.steps}, err
	}

	if e.docker == nil {
		rec.finish(step, "failed", "未连接 Docker Engine")
		return Result{Steps: rec.steps}, fmt.Errorf("docker_unavailable: 未连接 Docker Engine")
	}

	if err := e.validateBinds(&plan); err != nil {
		rec.finish(step, "failed", err.Error())
		return Result{Steps: rec.steps}, err
	}
	rec.finish(step, "succeeded", "")

	if err := e.apply(ctx, &plan, rec); err != nil {
		states, _ := e.inspectStates(ctx, plan.DeploymentID)
		return Result{Containers: states, Steps: rec.steps}, err
	}

	states, err := e.inspectStates(ctx, plan.DeploymentID)
	return Result{Containers: states, Steps: rec.steps}, err
}

func (e *Executor) Remove(ctx context.Context, deploymentID string, purgeVolumes bool) (Result, error) {
	if e.isProcessDeployment(deploymentID) {
		return e.removeProcesses(ctx, deploymentID, purgeVolumes)
	}

	if e.docker == nil {
		return Result{}, fmt.Errorf("docker_unavailable: 未连接 Docker Engine")
	}

	rec := &recorder{}
	step := rec.start("stop")
	existing, err := e.docker.ListByLabel(ctx, deploymentLabel, deploymentID)
	if err != nil {
		rec.finish(step, "failed", err.Error())
		return Result{Steps: rec.steps}, err
	}

	var volumes []string
	networkSet := map[string]bool{networkName(deploymentID): true}
	for _, item := range existing {
		inspected, inspectErr := e.docker.Inspect(ctx, item.ID)
		if inspectErr == nil {
			volumes = append(volumes, inspected.Volumes...)
			for _, network := range inspected.Networks {
				if strings.HasPrefix(network, "cardo-app-") && network != sharedNetwork {
					networkSet[network] = true
				}
			}
		}
	}

	step = rec.start("remove-containers")
	for _, item := range existing {
		if err := e.docker.StopContainer(ctx, item.ID, 10); err != nil {
			rec.finish(step, "failed", err.Error())
			return Result{Steps: rec.steps}, err
		}
		if err := e.docker.RemoveContainer(ctx, item.ID); err != nil {
			rec.finish(step, "failed", err.Error())
			return Result{Steps: rec.steps}, err
		}
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("network")
	for network := range networkSet {
		if err := e.docker.RemoveNetwork(ctx, network); err != nil {
			rec.finish(step, "failed", err.Error())
			return Result{Steps: rec.steps}, err
		}
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("files")
	if err := os.RemoveAll(filepath.Join(e.dataRoot, deploymentID)); err != nil {
		rec.finish(step, "failed", err.Error())
		return Result{Steps: rec.steps}, err
	}
	rec.finish(step, "succeeded", "")

	if purgeVolumes {
		step = rec.start("volumes")
		seen := map[string]bool{}
		for _, name := range volumes {
			if name == "" || seen[name] {
				continue
			}
			seen[name] = true
			if err := e.docker.RemoveVolume(ctx, name); err != nil {
				rec.finish(step, "failed", err.Error())
				return Result{Steps: rec.steps}, err
			}
		}
		rec.finish(step, "succeeded", "")
	}

	return Result{Steps: rec.steps}, nil
}

func (e *Executor) Stop(ctx context.Context, deploymentID string) (Result, error) {
	if e.isProcessDeployment(deploymentID) {
		return e.stopProcesses(ctx, deploymentID)
	}

	return e.simple(ctx, deploymentID, "stop", func(id string) error {
		return e.docker.StopContainer(ctx, id, 10)
	})
}

func (e *Executor) Start(ctx context.Context, deploymentID string) (Result, error) {
	if e.isProcessDeployment(deploymentID) {
		return e.startProcesses(ctx, deploymentID)
	}

	return e.simple(ctx, deploymentID, "start", func(id string) error {
		return e.docker.StartContainer(ctx, id)
	})
}

func (e *Executor) Restart(ctx context.Context, deploymentID string) (Result, error) {
	if e.isProcessDeployment(deploymentID) {
		return e.processAction(ctx, deploymentID, "process/restart", restartUnit)
	}

	if e.docker == nil {
		return Result{}, fmt.Errorf("docker_unavailable: 未连接 Docker Engine")
	}

	rec := &recorder{}
	step := rec.start("restart")
	existing, err := e.docker.ListByLabel(ctx, deploymentLabel, deploymentID)
	if err != nil {
		rec.finish(step, "failed", err.Error())
		return Result{Steps: rec.steps}, err
	}

	for _, item := range existing {
		if err := e.docker.StopContainer(ctx, item.ID, 10); err != nil {
			rec.finish(step, "failed", err.Error())
			return Result{Steps: rec.steps}, err
		}
		if err := e.docker.StartContainer(ctx, item.ID); err != nil {
			rec.finish(step, "failed", err.Error())
			return Result{Steps: rec.steps}, err
		}
	}
	rec.finish(step, "succeeded", "")

	states, err := e.inspectStates(ctx, deploymentID)
	return Result{Containers: states, Steps: rec.steps}, err
}

func networkName(deploymentID string) string {
	short := strings.ReplaceAll(deploymentID, "-", "")
	if len(short) > 12 {
		short = short[:12]
	}
	return "cardo-app-" + short
}
