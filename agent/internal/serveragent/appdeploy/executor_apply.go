package appdeploy

import (
	"context"
	"fmt"
	"strings"
	"time"

	"cardo-agent/internal/dockerapi"
)

// 容器计划的执行编排：网络/镜像/卷准备、旧容器替换、钩子与创建启动。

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
		auth := toRegistryAuth(container.Registry)
		if err := e.docker.EnsureImageWithAuth(ctx, container.Image, auth); err != nil {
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

	step = rec.start("hook/pre-stop")
	e.runPreStopHooks(ctx, plan, existing, rec, step)
	rec.finish(step, "succeeded", "")

	step = rec.start("stop-old")
	for _, item := range existing {
		if err := e.docker.StopContainer(ctx, item.ID, stopTimeout(plan)); err != nil {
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
	e.pruneFileRevisions(plan.DeploymentID, plan.RevisionID)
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
		if spec.NetworkMode != "host" && spec.NetworkMode != "none" {
			if err := e.docker.ConnectNetwork(ctx, id, sharedNetwork, container.SharedAlias); err != nil {
				rec.finish(step, "failed", err.Error())
				e.cleanup(ctx, append(created, id))
				return err
			}

			seenNetworks := map[string]bool{plan.Network: true, sharedNetwork: true}
			for _, network := range container.Networks {
				name := strings.TrimSpace(network)
				if name == "" || seenNetworks[name] {
					continue
				}
				seenNetworks[name] = true

				if err := e.docker.ConnectNetwork(ctx, id, name, container.SharedAlias); err != nil {
					connectErr := fmt.Errorf("连接额外网络 %s 失败: %w", name, err)
					rec.finish(step, "failed", connectErr.Error())
					e.cleanup(ctx, append(created, id))
					return connectErr
				}
			}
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

	step = rec.start("hook/post-start")
	if err := e.runPostStartHooks(ctx, plan, created, rec, step); err != nil {
		rec.finish(step, "failed", err.Error())
		e.cleanup(ctx, created)
		return err
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("health")
	if err := e.waitContainerHealth(ctx, plan, created); err != nil {
		rec.finish(step, "failed", err.Error())
		e.cleanup(ctx, created)
		return err
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("inspect")
	if _, err := e.inspectStates(ctx, plan.DeploymentID); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")
	return nil
}

// runPreStopHooks 先跑组件级钩子，再跑计划级钩子；失败只记录不阻断替换。
func (e *Executor) runPreStopHooks(
	ctx context.Context,
	plan *Plan,
	existing []dockerapi.Container,
	rec *recorder,
	step int,
) {
	byAlias := map[string]string{}
	for _, item := range existing {
		byAlias[item.Labels[containerLabel]] = item.ID
	}

	for _, container := range plan.Containers {
		if len(container.PreStop) == 0 {
			continue
		}

		id, ok := byAlias[container.Alias]
		if !ok {
			continue
		}

		if _, _, err := e.docker.Exec(ctx, id, container.PreStop, 30*time.Second); err != nil {
			noteStep(rec, step, "preStop("+container.Alias+") 失败，已继续: "+err.Error())
		}
	}

	if len(plan.Hooks.PreStop) > 0 && len(existing) > 0 {
		if _, _, err := e.docker.Exec(ctx, existing[0].ID, plan.Hooks.PreStop, 30*time.Second); err != nil {
			noteStep(rec, step, "preStop 钩子失败，已继续: "+err.Error())
		}
	}
}

func (e *Executor) runPostStartHooks(
	ctx context.Context,
	plan *Plan,
	created []string,
	rec *recorder,
	step int,
) error {
	index := 0
	for _, container := range plan.Containers {
		if index >= len(created) {
			break
		}
		id := created[index]
		index++

		if len(container.PostStart) == 0 {
			continue
		}

		if _, _, err := e.docker.Exec(ctx, id, container.PostStart, 60*time.Second); err != nil {
			message := "postStart(" + container.Alias + ") 失败: " + err.Error()
			noteStep(rec, step, message)
			return fmt.Errorf("%s", message)
		}
	}

	if len(plan.Hooks.PostStart) > 0 && len(created) > 0 {
		if _, _, err := e.docker.Exec(ctx, created[0], plan.Hooks.PostStart, 60*time.Second); err != nil {
			message := "postStart 钩子失败: " + err.Error()
			noteStep(rec, step, message)
			return fmt.Errorf("%s", message)
		}
	}

	return nil
}

func noteStep(rec *recorder, index int, message string) {
	if index < 0 || index >= len(rec.steps) {
		return
	}

	if rec.steps[index].Message == "" {
		rec.steps[index].Message = message
	}
}

func toRegistryAuth(registry *Registry) *dockerapi.RegistryAuth {
	if registry == nil || registry.Username == "" {
		return nil
	}

	return &dockerapi.RegistryAuth{
		ServerAddress: registry.Server,
		Username:      registry.Username,
		Password:      registry.Password,
	}
}

func stopTimeout(plan *Plan) int {
	timeout := 10
	for _, process := range plan.Processes {
		if process.TimeoutStopSeconds > timeout {
			timeout = process.TimeoutStopSeconds
		}
	}
	return timeout
}
