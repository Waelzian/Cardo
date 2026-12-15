//go:build windows

package serveragent

import (
	"fmt"
	"time"

	"golang.org/x/sys/windows"
	"golang.org/x/sys/windows/svc"
	"golang.org/x/sys/windows/svc/mgr"
)

// waitForExit 用 SYNCHRONIZE 句柄等待旧服务进程退出；Windows 上 Signal(0) 不可用。
func waitForExit(pid int, timeout time.Duration) {
	if pid <= 0 {
		return
	}

	handle, err := windows.OpenProcess(windows.SYNCHRONIZE, false, uint32(pid))
	if err != nil {
		time.Sleep(2 * time.Second)
		return
	}
	defer windows.CloseHandle(handle)

	event, err := windows.WaitForSingleObject(handle, uint32(timeout/time.Millisecond))
	if err != nil || event != 0 {
		// 0 即 WAIT_OBJECT_0；超时或查询失败时给旧进程留出退出时间。
		time.Sleep(2 * time.Second)
	}
}

func startService(name string) error {
	if name == "" {
		return fmt.Errorf("未提供服务名")
	}

	manager, err := mgr.Connect()
	if err != nil {
		return err
	}
	defer manager.Disconnect()

	service, err := manager.OpenService(name)
	if err != nil {
		return err
	}
	defer service.Close()

	if err := service.Start(); err != nil {
		if err == windows.ERROR_SERVICE_ALREADY_RUNNING {
			return nil
		}
		return err
	}

	return nil
}

func stopService(name string) error {
	if name == "" {
		return nil
	}

	manager, err := mgr.Connect()
	if err != nil {
		return err
	}
	defer manager.Disconnect()

	service, err := manager.OpenService(name)
	if err != nil {
		return err
	}
	defer service.Close()

	// 已停止时 Control 会返回错误，这里统一以最终状态为准。
	service.Control(svc.Stop)

	deadline := time.Now().Add(20 * time.Second)
	for time.Now().Before(deadline) {
		status, err := service.Query()
		if err == nil && status.State == svc.Stopped {
			return nil
		}
		time.Sleep(250 * time.Millisecond)
	}

	return fmt.Errorf("服务 %s 未在超时内停止", name)
}

func serviceActive(name string) bool {
	if name == "" {
		return false
	}

	manager, err := mgr.Connect()
	if err != nil {
		return false
	}
	defer manager.Disconnect()

	service, err := manager.OpenService(name)
	if err != nil {
		return false
	}
	defer service.Close()

	status, err := service.Query()
	return err == nil && status.State == svc.Running
}

func verifyServiceRunning(name string, timeout time.Duration) error {
	if name == "" {
		return nil
	}

	manager, err := mgr.Connect()
	if err != nil {
		return err
	}
	defer manager.Disconnect()

	service, err := manager.OpenService(name)
	if err != nil {
		return err
	}
	defer service.Close()

	deadline := time.Now().Add(timeout)
	var runningSince time.Time

	for time.Now().Before(deadline) {
		status, err := service.Query()
		if err == nil {
			switch status.State {
			case svc.Running:
				if runningSince.IsZero() {
					runningSince = time.Now()
				} else if time.Since(runningSince) >= 5*time.Second {
					// 连续 5s 运行才认为启动成功，避免进程刚起就崩溃被误判。
					return nil
				}
			case svc.Stopped:
				return fmt.Errorf("服务 %s 已停止", name)
			}
		}

		time.Sleep(500 * time.Millisecond)
	}

	return fmt.Errorf("服务 %s 未保持运行", name)
}
