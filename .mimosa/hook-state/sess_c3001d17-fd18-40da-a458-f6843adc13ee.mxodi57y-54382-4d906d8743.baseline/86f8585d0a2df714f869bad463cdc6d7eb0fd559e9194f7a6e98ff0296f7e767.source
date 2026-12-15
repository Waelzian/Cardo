package serveragent

import (
	"context"
	"fmt"
	"io"
	"os/exec"
	"runtime"
	"strconv"
)

// startLogFollow 启动跟随型日志源；调用方负责关闭读写端并在退出时取消 ctx。
func startLogFollow(ctx context.Context, source, target string, tail int) (io.ReadCloser, error) {
	if runtime.GOOS == "windows" {
		return nil, fmt.Errorf("not_supported: Windows 暂不支持实时日志流")
	}

	tail = clamp(tail, 1, 5000)

	switch source {
	case "systemd":
		return startSystemdFollow(ctx, target, tail)
	case "file":
		return startFileFollow(ctx, target, tail)
	case "container":
		return startContainerFollow(ctx, target, tail)
	default:
		return nil, &agentError{code: "invalid_request", message: "不支持的日志源: " + source}
	}
}

func startSystemdFollow(ctx context.Context, unit string, tail int) (io.ReadCloser, error) {
	if err := validateUnitName(unit); err != nil {
		return nil, err
	}

	journalctl, err := exec.LookPath("journalctl")
	if err != nil {
		return nil, fmt.Errorf("服务器上没有 journalctl")
	}

	command := exec.CommandContext(
		ctx,
		journalctl,
		"-u", unit,
		"-f",
		"--lines", strconv.Itoa(tail),
		"--no-pager",
		"-o", "short-iso",
	)

	return startPipe(command, "读取 systemd 日志失败")
}

func startFileFollow(ctx context.Context, path string, tail int) (io.ReadCloser, error) {
	handle, err := openRootedRead(path)
	if err != nil {
		return nil, err
	}
	defer handle.Close()

	info, err := handle.root.Stat(handle.rel)
	if err != nil {
		return nil, fmt.Errorf("读取文件失败: %w", err)
	}

	if info.IsDir() {
		return nil, &agentError{code: "invalid_request", message: "目录不能作为日志文件"}
	}

	tailBinary, err := exec.LookPath("tail")
	if err != nil {
		return nil, fmt.Errorf("服务器上没有 tail")
	}

	// -F 按文件名跟随轮转，路径已在文件根白名单内校验；以独立参数传入，不经过 Shell。
	command := exec.CommandContext(
		ctx,
		tailBinary,
		"--lines", strconv.Itoa(tail),
		"--follow=name",
		"--retry",
		"--",
		handle.path,
	)

	return startPipe(command, "读取文件日志失败")
}

func startContainerFollow(ctx context.Context, id string, tail int) (io.ReadCloser, error) {
	if err := validateTarget(id); err != nil {
		return nil, err
	}

	cli, err := containerCLI()
	if err != nil {
		return nil, err
	}

	command := exec.CommandContext(ctx, cli, "logs", "--follow", "--tail", strconv.Itoa(tail), id)
	return startPipe(command, "读取容器日志失败")
}

// startPipe 合并 stdout/stderr：journalctl 与 podman logs 都可能写 stderr。
func startPipe(command *exec.Cmd, label string) (io.ReadCloser, error) {
	reader, writer := io.Pipe()
	command.Stdout = writer
	command.Stderr = writer

	if err := command.Start(); err != nil {
		_ = writer.Close()
		return nil, fmt.Errorf("%s: %w", label, err)
	}

	go func() {
		_ = writer.CloseWithError(command.Wait())
	}()

	return reader, nil
}
