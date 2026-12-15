package appdeploy

import (
	"context"
	"fmt"
)

// 运行时判定与状态回读。

// isProcessDeployment 通过本机 meta.json 判定运行时；没有记录时按容器处理。
func (e *Executor) isProcessDeployment(deploymentID string) bool {
	meta, err := loadMeta(e.dataRoot, deploymentID)
	return err == nil && meta.Runtime == processRuntime
}

func (e *Executor) simple(
	ctx context.Context,
	deploymentID string,
	phase string,
	action func(id string) error) (Result, error) {
	if e.docker == nil {
		return Result{}, fmt.Errorf("docker_unavailable: 未连接 Docker Engine")
	}

	rec := &recorder{}
	step := rec.start(phase)
	existing, err := e.docker.ListByLabel(ctx, deploymentLabel, deploymentID)
	if err != nil {
		rec.finish(step, "failed", err.Error())
		return Result{Steps: rec.steps}, err
	}
	for _, item := range existing {
		if err := action(item.ID); err != nil {
			rec.finish(step, "failed", err.Error())
			states, _ := e.inspectStates(ctx, deploymentID)
			return Result{Containers: states, Steps: rec.steps}, err
		}
	}
	rec.finish(step, "succeeded", "")
	states, err := e.inspectStates(ctx, deploymentID)
	return Result{Containers: states, Steps: rec.steps}, err
}

func (e *Executor) Inspect(ctx context.Context, deploymentID string) (Result, error) {
	states, err := e.inspect(ctx, deploymentID)
	return Result{Containers: states}, err
}

// inspect 按 meta.json 路由到进程或容器状态查询。
func (e *Executor) inspect(ctx context.Context, deploymentID string) ([]ContainerState, error) {
	if e.isProcessDeployment(deploymentID) {
		result, err := e.inspectProcesses(ctx, deploymentID)
		return result.Containers, err
	}

	if e.docker == nil {
		return nil, fmt.Errorf("docker_unavailable: 未连接 Docker Engine")
	}

	return e.inspectStates(ctx, deploymentID)
}

func (e *Executor) inspectStates(ctx context.Context, deploymentID string) ([]ContainerState, error) {
	items, err := e.docker.ListByLabel(ctx, deploymentLabel, deploymentID)
	if err != nil {
		return nil, err
	}

	states := make([]ContainerState, 0, len(items))
	for _, item := range items {
		state := ContainerState{
			Name:  item.Name,
			ID:    item.ID,
			State: item.State,
			Image: item.Image,
		}
		if inspected, inspectErr := e.docker.Inspect(ctx, item.ID); inspectErr == nil {
			state.State = inspected.State
			state.Health = inspected.Health
			if inspected.Image != "" {
				state.Image = inspected.Image
			}
			if !inspected.Started.IsZero() {
				state.StartedAt = inspected.Started.Unix()
			}
		}
		states = append(states, state)
	}
	return states, nil
}
