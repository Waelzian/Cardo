package containercli

import (
	"bytes"
	"context"
	"os"
	"os/exec"
	"strings"

	"cardo-agent/internal/runtime"
)

// 顶层子命令白名单；其余一律拒绝，避免代理被当作任意 CLI 转发器。
func allowedSubcommand(name string) bool {
	switch name {
	case "info", "inspect", "cp", "exec", "restart", "--version":
		return true
	default:
		return false
	}
}

// run 执行白名单内的容器 CLI 子命令。参数以 argv 数组传递，不经过 shell。
func (e *Executor) run(args ...string) error {
	return e.runCtx(context.Background(), args...)
}

func (e *Executor) runCtx(ctx context.Context, args ...string) error {
	_, err := e.outputCtx(ctx, args...)
	return err
}

func (e *Executor) output(args ...string) (string, error) {
	return e.outputCtx(context.Background(), args...)
}

func (e *Executor) outputCtx(ctx context.Context, args ...string) (string, error) {
	if len(args) == 0 || !allowedSubcommand(args[0]) {
		return "", runtime.NewReason(
			"operation_unsupported",
			"容器命令不在白名单内。",
			map[string]any{"command": firstArg(args)})
	}

	if ctx.Err() != nil {
		return "", ctx.Err()
	}

	// 直接构造 argv，不拼接命令行字符串，也不启动 shell。
	argv := make([]string, 0, len(args)+1)
	argv = append(argv, e.binary)
	argv = append(argv, args...)
	command := &exec.Cmd{
		Path: e.binary,
		Args: argv,
	}
	var output bytes.Buffer
	command.Stdout = &output
	command.Stderr = &output

	if err := command.Start(); err != nil {
		return "", runtime.NewReason(
			"command_failed",
			"运行时命令启动失败。",
			map[string]any{"command": args[0], "reason": err.Error()})
	}

	done := make(chan error, 1)
	go func() {
		done <- command.Wait()
	}()

	var err error
	select {
	case err = <-done:
	case <-ctx.Done():
		if command.Process != nil {
			_ = command.Process.Kill()
		}
		<-done
		return "", ctx.Err()
	}

	if ctx.Err() != nil {
		return "", ctx.Err()
	}

	message := strings.TrimSpace(output.String())
	if len(message) > 800 {
		message = message[:800]
	}

	if err != nil {
		if strings.Contains(strings.ToLower(message), "permission denied") {
			return "", runtime.NewReason(
				"permission_denied",
				"运行时拒绝访问；请检查代理账号权限。",
				map[string]any{"command": args[0], "output": message})
		}
		return "", runtime.NewReason(
			"command_failed",
			"运行时命令失败。",
			map[string]any{"command": args[0], "output": message})
	}

	return output.String(), nil
}

func firstArg(args []string) string {
	if len(args) == 0 {
		return ""
	}
	return args[0]
}

// exec 在 APISIX 容器内执行固定命令。
func (e *Executor) exec(args ...string) error {
	return e.execCtx(context.Background(), args...)
}

func (e *Executor) execCtx(ctx context.Context, args ...string) error {
	commandArgs := make([]string, 0, len(args)+2)
	commandArgs = append(commandArgs, "exec", e.opts.Container)
	commandArgs = append(commandArgs, args...)
	return e.runCtx(ctx, commandArgs...)
}

func (e *Executor) copyFromContainer(source, target string) error {
	return e.copyFromContainerCtx(context.Background(), source, target)
}

func (e *Executor) copyFromContainerCtx(ctx context.Context, source, target string) error {
	return e.runCtx(ctx, "cp", e.opts.Container+":"+source, target)
}

func (e *Executor) copyToContainer(source, target string) error {
	return e.copyToContainerCtx(context.Background(), source, target)
}

func (e *Executor) copyToContainerCtx(ctx context.Context, source, target string) error {
	return e.runCtx(ctx, "cp", source, e.opts.Container+":"+target)
}

func (e *Executor) copyToContainerBytes(data []byte, target string) error {
	return e.copyToContainerBytesCtx(context.Background(), data, target)
}

func (e *Executor) copyToContainerBytesCtx(ctx context.Context, data []byte, target string) error {
	if ctx.Err() != nil {
		return ctx.Err()
	}

	temp, err := os.CreateTemp(e.dataDir, "upload-*")
	if err != nil {
		return err
	}
	path := temp.Name()
	defer os.Remove(path)

	if _, err := temp.Write(data); err != nil {
		_ = temp.Close()
		return err
	}
	_ = temp.Close()

	return e.copyToContainerCtx(ctx, path, target)
}
