package serveragent

import (
	"fmt"
	"runtime"

	"cardo-agent/internal/dockerapi"
	agentv1 "cardo-agent/internal/proto/agentv1"
)

// startContainerTerminal 在容器内打开 TTY 交互进程。
// 连接由 Docker hijack 持有，Resize 走 exec resize，Wait 轮询 exec 状态。
func (s *controlSession) startContainerTerminal(
	request *agentv1.TerminalOpen,
	cols, rows int,
) (terminalProcess, error) {
	if runtime.GOOS == "windows" {
		return nil, fmt.Errorf("not_supported: Windows 节点不支持容器终端")
	}

	if err := validateTarget(request.ContainerId); err != nil {
		return nil, err
	}

	if err := validateContainerShell(request.Shell); err != nil {
		return nil, err
	}

	client, err := s.runner.ensureDocker(s.ctx)
	if err != nil {
		return nil, err
	}

	terminal, err := client.ExecPTY(
		s.ctx,
		request.ContainerId,
		[]string{resolveContainerShell(request.Shell)},
		request.User,
		cols,
		rows,
	)
	if err != nil {
		return nil, err
	}

	return terminal, nil
}

var _ terminalProcess = (*dockerapi.ExecTerminal)(nil)
