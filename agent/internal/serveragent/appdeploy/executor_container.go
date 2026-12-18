package appdeploy

import (
	"context"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"time"

	"cardo-agent/internal/dockerapi"
)

// toSpec 把计划中的容器配置翻译成 Docker 创建参数。
func toSpec(plan *Plan, container Container, binds []dockerapi.Mount) dockerapi.ContainerSpec {
	ports := make([]dockerapi.Port, 0, len(container.Ports))
	for _, port := range container.Ports {
		ports = append(ports, dockerapi.Port{
			ContainerPort: port.ContainerPort,
			HostPort:      port.HostPort,
			HostIP:        port.HostIP,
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

	for _, bind := range container.Binds {
		binds = append(binds, dockerapi.Mount{
			BindSource:    bind.Source,
			ContainerPath: bind.ContainerPath,
			ReadOnly:      bind.ReadOnly,
		})
	}

	spec := dockerapi.ContainerSpec{
		Name:          container.Name,
		Alias:         container.Alias,
		Image:         container.Image,
		Network:       plan.Network,
		Command:       container.Command,
		Args:          container.Args,
		Env:           container.Env,
		Ports:         ports,
		Volumes:       mounts,
		Binds:         binds,
		Labels:        container.Labels,
		RestartPolicy: container.RestartPolicy,
		NetworkMode:   container.NetworkMode,
		ExtraHosts:    container.ExtraHosts,
		ReadOnlyRoot:  container.ReadOnlyRootfs,
	}

	for _, ulimit := range container.Ulimits {
		spec.Ulimits = append(spec.Ulimits, dockerapi.UlimitSpec{
			Name: ulimit.Name,
			Soft: ulimit.Soft,
			Hard: ulimit.Hard,
		})
	}

	if container.ShmSizeBytes != nil {
		spec.ShmSize = *container.ShmSizeBytes
	}

	if container.Resources != nil {
		if container.Resources.Cpus != nil {
			spec.NanoCPUs = int64(*container.Resources.Cpus * 1e9)
		}
		if container.Resources.MemoryBytes != nil {
			spec.Memory = *container.Resources.MemoryBytes
		}
	}

	if container.PidsLimit != nil {
		spec.PidsLimit = *container.PidsLimit
	}
	spec.LogMaxSize = container.LogMaxSize
	spec.LogMaxFile = container.LogMaxFile

	if health := containerHealth(container.HealthCheck); health != nil {
		spec.HealthCheck = health
	}

	return spec
}

// containerHealth 把 http/tcp 探针翻译成 Docker CMD-SHELL；command 原样透传。
func containerHealth(health *HealthCheck) *dockerapi.HealthCheck {
	if health == nil {
		return nil
	}

	timeout := seconds(health.TimeoutSeconds, 3)

	switch health.Type {
	case "http":
		if strings.TrimSpace(health.URL) == "" {
			return nil
		}
		command := fmt.Sprintf(
			"wget -q -O /dev/null --timeout=%d %s || curl -fsS -m %d -o /dev/null %s",
			int(timeout.Seconds()), shellQuote(health.URL),
			int(timeout.Seconds()), shellQuote(health.URL))
		return &dockerapi.HealthCheck{
			Test:        []string{"CMD-SHELL", command},
			Interval:    seconds(health.IntervalSeconds, 10),
			Timeout:     timeout,
			StartPeriod: seconds(health.StartPeriodSeconds, 0),
			Retries:     health.Retries,
		}

	case "tcp":
		if health.Port <= 0 {
			return nil
		}
		command := fmt.Sprintf(
			"nc -z -w %d 127.0.0.1 %d || (echo > /dev/tcp/127.0.0.1/%d)",
			int(timeout.Seconds()), health.Port, health.Port)
		return &dockerapi.HealthCheck{
			Test:        []string{"CMD-SHELL", command},
			Interval:    seconds(health.IntervalSeconds, 10),
			Timeout:     timeout,
			StartPeriod: seconds(health.StartPeriodSeconds, 0),
			Retries:     health.Retries,
		}

	default:
		if len(health.Command) == 0 {
			return nil
		}
		return &dockerapi.HealthCheck{
			Test:        health.Command,
			Interval:    seconds(health.IntervalSeconds, 10),
			Timeout:     timeout,
			StartPeriod: seconds(health.StartPeriodSeconds, 0),
			Retries:     health.Retries,
		}
	}
}

func shellQuote(value string) string {
	return "'" + strings.ReplaceAll(value, "'", `'\''`) + "'"
}

// writeFiles 写入容器配置文件并返回只读挂载；受控目录按部署+修订隔离。
func (e *Executor) writeFiles(plan *Plan) (map[string][]dockerapi.Mount, error) {
	root := filepath.Join(e.dataRoot, plan.DeploymentID, "files", plan.RevisionID)

	result := map[string][]dockerapi.Mount{}
	for _, container := range plan.Containers {
		if len(container.Files) == 0 {
			continue
		}

		dir := filepath.Join(root, container.Alias)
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
				ReadOnly:      !file.Writable,
			})
		}
	}

	return result, nil
}

// pruneFileRevisions 仅保留当前修订的配置目录；旧修订在回滚时会按计划重新写入。
func (e *Executor) pruneFileRevisions(deploymentID, currentRevisionID string) {
	root := filepath.Join(e.dataRoot, deploymentID, "files")
	entries, err := os.ReadDir(root)
	if err != nil {
		return
	}
	for _, entry := range entries {
		if !entry.IsDir() || entry.Name() == currentRevisionID {
			continue
		}
		_ = os.RemoveAll(filepath.Join(root, entry.Name()))
	}
}

// validateBinds 校验宿主挂载全部命中文件根白名单；白名单为空时拒绝所有 Bind Mount。
func (e *Executor) validateBinds(plan *Plan) error {
	for _, container := range plan.Containers {
		for _, bind := range container.Binds {
			source := filepath.Clean(bind.Source)
			if !filepath.IsAbs(source) || !isUnderAnyRoot(source, e.bindRoots) {
				return fmt.Errorf(
					"bind_not_allowed: 宿主挂载 %q 不在节点文件根白名单内",
					bind.Source)
			}
		}
	}

	return nil
}

func isUnderAnyRoot(source string, roots []string) bool {
	if len(roots) == 0 {
		return false
	}

	cleaned := filepath.Clean(source)
	for _, root := range roots {
		if strings.TrimSpace(root) == "" {
			continue
		}

		base := filepath.Clean(root)
		relative, err := filepath.Rel(base, cleaned)
		if err != nil {
			continue
		}

		if relative == "." || (relative != ".." && !strings.HasPrefix(relative, ".."+string(filepath.Separator))) {
			return true
		}
	}

	return false
}

func (e *Executor) cleanup(ctx context.Context, ids []string) {
	cleanupCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), 30*time.Second)
	defer cancel()
	for _, id := range ids {
		_ = e.docker.StopContainer(cleanupCtx, id, 1)
		_ = e.docker.RemoveContainer(cleanupCtx, id)
	}
}

func seconds(value, fallback int) time.Duration {
	if value <= 0 {
		value = fallback
	}
	return time.Duration(value) * time.Second
}
