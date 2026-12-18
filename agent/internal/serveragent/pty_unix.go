//go:build !windows

package serveragent

import (
	"os"
	"os/exec"
	"sync"
	"syscall"
	"time"

	"github.com/creack/pty"
)

type unixTerminal struct {
	file      *os.File
	cmd       *exec.Cmd
	closeOnce sync.Once
	closeErr  error
	waitOnce  sync.Once
	waitDone  chan struct{}
	waitCode  int
	waitErr   error
}

func startTerminal(shell string, cols, rows int) (terminalProcess, error) {
	command := exec.Command(shell)
	command.Env = append(os.Environ(), "TERM=xterm-256color")

	// pty.Start 会为子进程设置 Setsid/Setctty，使 -pid 即独立进程组。
	file, err := pty.Start(command)
	if err != nil {
		return nil, err
	}

	terminal := &unixTerminal{
		file:     file,
		cmd:      command,
		waitDone: make(chan struct{}),
	}
	_ = terminal.Resize(cols, rows)
	return terminal, nil
}

func (t *unixTerminal) Read(p []byte) (int, error) { return t.file.Read(p) }

func (t *unixTerminal) Write(p []byte) (int, error) { return t.file.Write(p) }

func (t *unixTerminal) Resize(cols, rows int) error {
	return pty.Setsize(t.file, &pty.Winsize{
		Rows: uint16(rows),
		Cols: uint16(cols),
	})
}

// Close 先向终端进程组发 SIGHUP，500ms 内未退出再 SIGKILL，并关闭 PTY 主端。
// 必须幂等：读协程、状态变更与关闭消息可能并发调用。
func (t *unixTerminal) Close() error {
	t.closeOnce.Do(func() {
		if t.cmd.Process != nil {
			select {
			case <-t.waitDone:
				// 进程已经退出，避免向可能被复用的 PID 发送信号。
			default:
				pid := t.cmd.Process.Pid
				_ = syscall.Kill(-pid, syscall.SIGHUP)
				go func() {
					timer := time.NewTimer(500 * time.Millisecond)
					defer timer.Stop()
					select {
					case <-timer.C:
						select {
						case <-t.waitDone:
							// 信号发出前已自然退出。
						default:
							_ = syscall.Kill(-pid, syscall.SIGKILL)
						}
					case <-t.waitDone:
						// 正常退出。
					}
				}()
			}
		}

		t.closeErr = t.file.Close()
	})
	return t.closeErr
}

func (t *unixTerminal) Wait() (int, error) {
	t.waitOnce.Do(func() {
		defer close(t.waitDone)

		err := t.cmd.Wait()
		if exit, ok := err.(*exec.ExitError); ok {
			t.waitCode, t.waitErr = exit.ExitCode(), nil
			return
		}

		if err != nil {
			t.waitCode, t.waitErr = -1, err
			return
		}

		t.waitCode, t.waitErr = 0, nil
	})
	return t.waitCode, t.waitErr
}

func platformDefaultShell() string {
	for _, candidate := range []string{"/bin/bash", "/bin/zsh", "/bin/sh"} {
		if _, err := os.Stat(candidate); err == nil {
			return candidate
		}
	}

	return "/bin/sh"
}

func platformShell(name string) string {
	if name == "cmd" || name == "powershell" {
		return platformDefaultShell()
	}

	if path, err := exec.LookPath(name); err == nil {
		return path
	}

	return platformDefaultShell()
}
