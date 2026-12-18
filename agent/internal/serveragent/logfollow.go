package serveragent

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"io"
	"io/fs"
	"os"
	"os/exec"
	"runtime"
	"strconv"
	"time"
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

// startFileFollow 通过 os.Root 打开并持续跟随文件，不再把路径交给外部 tail：
// 路径/符号链接始终在允许根目录内解析，轮转时也通过根句柄重新打开，消除 TOCTOU。
func startFileFollow(ctx context.Context, path string, tail int) (io.ReadCloser, error) {
	handle, err := openRootedRead(path)
	if err != nil {
		return nil, err
	}

	info, err := handle.root.Stat(handle.rel)
	if err != nil {
		handle.Close()
		return nil, &agentError{
			code:    fileErrorCode(err),
			message: fmt.Sprintf("读取文件失败: %v", err),
		}
	}

	if info.IsDir() {
		handle.Close()
		return nil, &agentError{code: "invalid_request", message: "目录不能作为日志文件"}
	}

	if !info.Mode().IsRegular() {
		handle.Close()
		return nil, &agentError{code: "invalid_request", message: "只能跟随普通日志文件"}
	}

	file, err := handle.root.Open(handle.rel)
	if err != nil {
		handle.Close()
		return nil, &agentError{
			code:    fileErrorCode(err),
			message: fmt.Sprintf("读取文件失败: %v", err),
		}
	}

	fileInfo, err := file.Stat()
	if err != nil {
		_ = file.Close()
		handle.Close()
		return nil, &agentError{
			code:    fileErrorCode(err),
			message: fmt.Sprintf("读取文件失败: %v", err),
		}
	}
	if fileInfo.IsDir() || !fileInfo.Mode().IsRegular() {
		_ = file.Close()
		handle.Close()
		return nil, &agentError{code: "invalid_request", message: "只能跟随普通日志文件"}
	}

	reader, writer := io.Pipe()
	go func() {
		_ = writer.CloseWithError(followRootedFile(ctx, handle, file, tail, writer))
	}()

	return reader, nil
}

func followRootedFile(
	ctx context.Context,
	handle *rootHandle,
	file *os.File,
	tail int,
	writer *io.PipeWriter,
) error {
	defer handle.Close()
	defer func() {
		if file != nil {
			_ = file.Close()
		}
	}()

	offset, err := initialFileFollowOffset(file, tail)
	if err != nil {
		return err
	}
	if _, err := file.Seek(offset, io.SeekStart); err != nil {
		return err
	}

	buffer := make([]byte, 32*1024)
	ticker := time.NewTicker(300 * time.Millisecond)
	defer ticker.Stop()

	for {
		for {
			if err := ctx.Err(); err != nil {
				return err
			}

			read, readErr := file.Read(buffer)
			if read > 0 {
				if _, writeErr := writer.Write(buffer[:read]); writeErr != nil {
					return nil
				}
			}

			if readErr == io.EOF {
				break
			}
			if readErr != nil {
				return readErr
			}
		}

		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-ticker.C:
		}

		pathInfo, statErr := handle.root.Stat(handle.rel)
		if statErr != nil {
			if errors.Is(statErr, fs.ErrNotExist) {
				continue
			}
			return statErr
		}

		reopen := false
		currentInfo, currentErr := file.Stat()
		if currentErr != nil {
			reopen = true
		} else if position, posErr := file.Seek(0, io.SeekCurrent); posErr != nil {
			reopen = true
		} else if !os.SameFile(pathInfo, currentInfo) || pathInfo.Size() < position {
			reopen = true
		}

		if !reopen {
			continue
		}

		reopened, openErr := handle.root.Open(handle.rel)
		if openErr != nil {
			if errors.Is(openErr, fs.ErrNotExist) {
				continue
			}
			return openErr
		}

		old := file
		file = reopened
		_ = old.Close()
	}
}

func initialFileFollowOffset(file *os.File, tail int) (int64, error) {
	info, err := file.Stat()
	if err != nil {
		return 0, err
	}

	size := info.Size()
	if size <= 0 {
		return 0, nil
	}

	const window = int64(4 << 20)
	start := int64(0)
	if size > window {
		start = size - window
	}

	if _, err := file.Seek(start, io.SeekStart); err != nil {
		return 0, err
	}

	data, err := io.ReadAll(io.LimitReader(file, size-start))
	if err != nil {
		return 0, err
	}

	offsetInWindow := tailStartOffset(data, tail)
	offset := start + int64(offsetInWindow)

	// 窗口从文件中间开始时，如未定位到完整行首则跳过被截断的首行。
	if start > 0 && offsetInWindow == 0 && len(data) > 0 {
		if index := bytes.IndexByte(data, '\n'); index >= 0 {
			offset = start + int64(index+1)
		}
	}

	return offset, nil
}

func tailStartOffset(data []byte, tail int) int {
	if tail <= 0 || len(data) == 0 {
		return len(data)
	}

	index := len(data)
	if data[index-1] == '\n' {
		index--
	}

	lines := 0
	for index > 0 {
		index--
		if data[index] == '\n' {
			lines++
			if lines >= tail {
				return index + 1
			}
		}
	}

	return 0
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
