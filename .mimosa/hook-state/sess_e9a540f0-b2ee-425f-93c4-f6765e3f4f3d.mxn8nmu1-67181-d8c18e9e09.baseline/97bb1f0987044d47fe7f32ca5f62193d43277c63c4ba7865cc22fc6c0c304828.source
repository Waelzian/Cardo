//go:build windows

package serveragent

import (
	"context"
	"fmt"
	"os"
	"path/filepath"

	"github.com/UserExistsError/conpty"
)

type windowsTerminal struct {
	pty *conpty.ConPty
}

func startTerminal(shell string, cols, rows int) (terminalProcess, error) {
	if !conpty.IsConPtyAvailable() {
		return nil, fmt.Errorf("当前系统不支持 ConPTY")
	}

	terminal, err := conpty.Start(shell, conpty.ConPtyDimensions(cols, rows))
	if err != nil {
		return nil, err
	}

	return &windowsTerminal{pty: terminal}, nil
}

func (t *windowsTerminal) Read(p []byte) (int, error) { return t.pty.Read(p) }

func (t *windowsTerminal) Write(p []byte) (int, error) { return t.pty.Write(p) }

func (t *windowsTerminal) Resize(cols, rows int) error { return t.pty.Resize(cols, rows) }

func (t *windowsTerminal) Close() error { return t.pty.Close() }

func (t *windowsTerminal) Wait() (int, error) {
	code, err := t.pty.Wait(context.Background())
	return int(code), err
}

func platformDefaultShell() string {
	return "cmd.exe"
}

func platformShell(name string) string {
	switch name {
	case "powershell", "pwsh":
		if path, err := findOnPath("pwsh.exe"); err == nil {
			return path
		}
		if path, err := findOnPath("powershell.exe"); err == nil {
			return path
		}
		return "powershell.exe"
	case "cmd":
		return "cmd.exe"
	default:
		return platformDefaultShell()
	}
}

func findOnPath(name string) (string, error) {
	path := os.Getenv("PATH")
	for _, entry := range filepath.SplitList(path) {
		candidate := filepath.Join(entry, name)
		if info, err := os.Stat(candidate); err == nil && !info.IsDir() {
			return candidate, nil
		}
	}

	return "", os.ErrNotExist
}
