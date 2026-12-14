package serveragent

import (
	"context"
	"fmt"
	"io"
)

// openContainerLogs 通过 Docker Engine API 读取容器日志；follow=true 时保持流。
// 容器工作台与日志页签共用这一入口，Windows 由 ensureDocker 统一返回 not_supported。
func (r *Runner) openContainerLogs(
	ctx context.Context,
	containerID string,
	tail int,
	follow bool,
) (io.ReadCloser, error) {
	if err := validateTarget(containerID); err != nil {
		return nil, err
	}

	client, err := r.ensureDocker(ctx)
	if err != nil {
		return nil, err
	}

	return client.Logs(ctx, containerID, clamp(tail, 1, 5000), follow)
}

// resolveContainerShell 把面板传入的 shell 名映射到容器内绝对路径。
// 未知值回落到 /bin/sh：绝大多数镜像都带 sh，bash 不一定存在。
func resolveContainerShell(shell string) string {
	switch shell {
	case "bash":
		return "/bin/bash"
	case "sh":
		return "/bin/sh"
	case "zsh":
		return "/bin/zsh"
	case "fish":
		return "/usr/bin/fish"
	default:
		return "/bin/sh"
	}
}

func validateContainerShell(shell string) error {
	if shell == "" {
		return nil
	}

	switch shell {
	case "auto", "bash", "sh", "zsh", "fish":
		return nil
	default:
		return fmt.Errorf("invalid_request: 不支持的容器 Shell %q", shell)
	}
}
