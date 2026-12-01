//go:build !windows

package serveragent

import (
	"os"
	"os/exec"

	"github.com/creack/pty"
)

type unixTerminal struct {
	file *os.File
	cmd  *exec.Cmd
}

func startTerminal(shell string, cols, rows int) (terminalProcess, error) {
	command := exec.Command(shell)
	command.Env = append(os.Environ(), "TERM=xterm-256color")

	file, err := pty.Start(command)
	if err != nil {
		return nil, err
	}

	terminal := &unixTerminal{file: file, cmd: command}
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

func (t *unixTerminal) Close() error { return t.file.Close() }

func (t *unixTerminal) Wait() (int, error) {
	err := t.cmd.Wait()
	if exit, ok := err.(*exec.ExitError); ok {
		return exit.ExitCode(), nil
	}

	if err != nil {
		return -1, err
	}

	return 0, nil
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
