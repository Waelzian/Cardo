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
	sharedNetwork   = "cardo-apps"
)

// Executor 在单个 Node 上执行应用计划；所有宿主路径都限制在 dataRoot 下。
type Executor struct {
	docker   *dockerapi.Client
	dataRoot string
	source   ArtifactSource
}

func New(docker *dockerapi.Client, dataRoot string, source ArtifactSource) *Executor {
	return &Executor{docker: docker, dataRoot: dataRoot, source: source}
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
	rec.finish(step, "succeeded", "")

	if plan.Runtime == "process" {
		if err := e.applyProcesses(ctx, &plan, rec); err != nil {
			states, _ := e.inspect(ctx, plan.DeploymentID)
			return Result{Containers: states, Steps: rec.steps}, err
		}

		states, err := e.inspect(ctx, plan.DeploymentID)
		return Result{Containers: states, Steps: rec.steps}, err
	}

	if e.docker == nil {
		return Result{Steps: rec.steps}, fmt.Errorf("docker_unavailable: 未连接 Docker Engine")
	}

	if err := e.apply(ctx, &plan, rec); err != nil {
		states, _ := e.inspectStates(ctx, plan.DeploymentID)
		return Result{Containers: states, Steps: rec.steps}, err
	}

	states, err := e.inspectStates(ctx, plan.DeploymentID)
	return Result{Containers: states, Steps: rec.steps}, err
}

func (e *Executor) apply(ctx context.Context, plan *Plan, rec *recorder) error {
	step := rec.start("network")
	if err := e.docker.EnsureNetwork(ctx, plan.Network); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	if err := e.docker.EnsureNetwork(ctx, sharedNetwork); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")

	for _, container := range plan.Containers {
		step = rec.start("image/" + container.Alias)
		if err := e.docker.EnsureImage(ctx, container.Image); err != nil {
			rec.finish(step, "failed", err.Error())
			return err
		}
		rec.finish(step, "succeeded", container.Image)

		step = rec.start("volumes/" + container.Alias)
		for _, mount := range container.Mounts {
			if err := e.docker.EnsureVolume(ctx, mount.Volume); err != nil {
				rec.finish(step, "failed", err.Error())
				return err
			}
		}
		rec.finish(step, "succeeded", "")
	}

	existing, err := e.docker.ListByLabel(ctx, deploymentLabel, plan.DeploymentID)
	if err != nil {
		return err
	}

	if len(plan.Hooks.PreStop) > 0 && len(existing) > 0 {
		step = rec.start("hook/pre-stop")
		_, _, hookErr := e.docker.Exec(ctx, existing[0].ID, plan.Hooks.PreStop, 30*time.Second)
		if hookErr != nil {
			rec.finish(step, "succeeded", "preStop 钩子失败，已继续: "+hookErr.Error())
		} else {
			rec.finish(step, "succeeded", "")
		}
	}

	step = rec.start("stop-old")
	for _, item := range existing {
		if err := e.docker.StopContainer(ctx, item.ID, 10); err != nil {
			rec.finish(step, "failed", err.Error())
			return err
		}
		if err := e.docker.RemoveContainer(ctx, item.ID); err != nil {
			rec.finish(step, "failed", err.Error())
			return err
		}
	}
	rec.finish(step, "succeeded", fmt.Sprintf("%d 个旧容器", len(existing)))

	step = rec.start("files")
	binds, err := e.writeFiles(plan)
	if err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("create")
	created := make([]string, 0, len(plan.Containers))
	for _, container := range plan.Containers {
		spec := toSpec(plan, container, binds[container.Name])
		id, err := e.docker.CreateContainer(ctx, spec)
		if err != nil {
			rec.finish(step, "failed", err.Error())
			e.cleanup(ctx, created)
			return err
		}
		if err := e.docker.ConnectNetwork(ctx, id, sharedNetwork, container.SharedAlias); err != nil {
			rec.finish(step, "failed", err.Error())
			e.cleanup(ctx, append(created, id))
			return err
		}
		created = append(created, id)
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("start")
	for _, id := range created {
		if err := e.docker.StartContainer(ctx, id); err != nil {
			rec.finish(step, "failed", err.Error())
			e.cleanup(ctx, created)
			return err
		}
	}
	rec.finish(step, "succeeded", "")

	if len(plan.Hooks.PostStart) > 0 && len(created) > 0 {
		step = rec.start("hook/post-start")
		if _, _, err := e.docker.Exec(ctx, created[0], plan.Hooks.PostStart, 30*time.Second); err != nil {
			rec.finish(step, "failed", err.Error())
			e.cleanup(ctx, created)
			return err
		}
		rec.finish(step, "succeeded", "")
	}

	step = rec.start("inspect")
	if _, err := e.inspectStates(ctx, plan.DeploymentID); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")
	return nil
}

func (e *Executor) Remove(ctx context.Context, deploymentID string, purgeVolumes bool) (Result, error) {
	if e.isProcessDeployment(deploymentID) {
		return e.removeProcesses(ctx, deploymentID)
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
	for _, item := range existing {
		inspected, inspectErr := e.docker.Inspect(ctx, item.ID)
		if inspectErr == nil {
			volumes = append(volumes, inspected.Volumes...)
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
	if err := e.docker.RemoveNetwork(ctx, networkName(deploymentID)); err != nil {
		rec.finish(step, "failed", err.Error())
		return Result{Steps: rec.steps}, err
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

func (e *Executor) writeFiles(plan *Plan) (map[string][]dockerapi.Mount, error) {
	root := filepath.Join(e.dataRoot, plan.DeploymentID)
	if err := os.RemoveAll(root); err != nil {
		return nil, fmt.Errorf("清理受控目录失败: %w", err)
	}

	result := map[string][]dockerapi.Mount{}
	for _, container := range plan.Containers {
		if len(container.Files) == 0 {
			continue
		}

		dir := filepath.Join(root, plan.RevisionID, container.Alias)
		if err := os.MkdirAll(dir, 0o700); err != nil {
			return nil, fmt.Errorf("创建文件目录失败: %w", err)
		}

		for index, file := range container.Files {
			name := fmt.Sprintf("%02d-%s", index, filepath.Base(file.ContainerPath))
			hostPath := filepath.Join(dir, name)
			mode := os.FileMode(file.Mode)
			if file.Mode == 0 {
				mode = 0o644
			}
			if err := os.WriteFile(hostPath, []byte(file.Content), mode); err != nil {
				return nil, fmt.Errorf("写入 %s 失败: %w", file.ContainerPath, err)
			}
			if err := os.Chmod(hostPath, mode); err != nil {
				return nil, fmt.Errorf("设置 %s 权限失败: %w", file.ContainerPath, err)
			}

			result[container.Name] = append(result[container.Name], dockerapi.Mount{
				BindSource:    hostPath,
				ContainerPath: file.ContainerPath,
				ReadOnly:      true,
			})
		}
	}

	return result, nil
}

func toSpec(plan *Plan, container Container, binds []dockerapi.Mount) dockerapi.ContainerSpec {
	ports := make([]dockerapi.Port, 0, len(container.Ports))
	for _, port := range container.Ports {
		ports = append(ports, dockerapi.Port{
			ContainerPort: port.ContainerPort,
			HostPort:      port.HostPort,
			Protocol:      port.Protocol,
		})
	}

	mounts := make([]dockerapi.Mount, 0, len(container.Mounts))
	for _, mount := range container.Mounts {
		mounts = append(mounts, dockerapi.Mount{
			Volume:        mount.Volume,
			ContainerPath: mount.ContainerPath,
			ReadOnly:      mount.ReadOnly,
		})
	}

	spec := dockerapi.ContainerSpec{
		Name:    container.Name,
		Alias:   container.Alias,
		Image:   container.Image,
		Network: plan.Network,
		Command: container.Command,
		Args:    container.Args,
		Env:     container.Env,
		Ports:   ports,
		Volumes: mounts,
		Binds:   binds,
		Labels:  container.Labels,
	}

	if container.Resources != nil {
		if container.Resources.Cpus != nil {
			spec.NanoCPUs = int64(*container.Resources.Cpus * 1e9)
		}
		if container.Resources.MemoryBytes != nil {
			spec.Memory = *container.Resources.MemoryBytes
		}
	}

	if container.HealthCheck != nil {
		spec.HealthCheck = &dockerapi.HealthCheck{
			Test:        container.HealthCheck.Command,
			Interval:    seconds(container.HealthCheck.IntervalSeconds, 10),
			Timeout:     seconds(container.HealthCheck.TimeoutSeconds, 3),
			StartPeriod: seconds(container.HealthCheck.StartPeriodSeconds, 0),
			Retries:     container.HealthCheck.Retries,
		}
	}

	return spec
}

func (e *Executor) cleanup(ctx context.Context, ids []string) {
	for _, id := range ids {
		_ = e.docker.StopContainer(ctx, id, 1)
		_ = e.docker.RemoveContainer(ctx, id)
	}
}

func seconds(value, fallback int) time.Duration {
	if value <= 0 {
		value = fallback
	}
	return time.Duration(value) * time.Second
}

func networkName(deploymentID string) string {
	short := strings.ReplaceAll(deploymentID, "-", "")
	if len(short) > 12 {
		short = short[:12]
	}
	return "cardo-app-" + short
}
