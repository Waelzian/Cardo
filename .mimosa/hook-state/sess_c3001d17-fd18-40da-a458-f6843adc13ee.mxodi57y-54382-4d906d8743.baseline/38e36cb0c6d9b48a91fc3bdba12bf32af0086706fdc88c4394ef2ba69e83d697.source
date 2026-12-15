//go:build !windows

package serveragent

import (
	"fmt"
	"os"
	"os/exec"
	"syscall"
	"time"
)

func waitForExit(pid int, timeout time.Duration) {
	if pid <= 0 {
		return
	}

	process, err := os.FindProcess(pid)
	if err != nil {
		time.Sleep(2 * time.Second)
		return
	}

	deadline := time.Now().Add(timeout)
	for time.Now().Before(deadline) {
		if err := process.Signal(syscall.Signal(0)); err != nil {
			return
		}
		time.Sleep(200 * time.Millisecond)
	}
}

func startService(name string) error {
	if name == "" {
		return fmt.Errorf("未提供服务名")
	}

	return exec.Command("systemctl", "restart", name).Run()
}

func stopService(name string) error {
	if name == "" {
		return nil
	}

	return exec.Command("systemctl", "stop", name).Run()
}

func serviceActive(name string) bool {
	if name == "" {
		return false
	}

	return exec.Command("systemctl", "is-active", "--quiet", name).Run() == nil
}

func verifyServiceRunning(name string, timeout time.Duration) error {
	if name == "" {
		return nil
	}

	deadline := time.Now().Add(timeout)
	for time.Now().Before(deadline) {
		if serviceActive(name) {
			return nil
		}
		time.Sleep(500 * time.Millisecond)
	}

	return fmt.Errorf("服务 %s 未保持运行", name)
}
