//go:build windows

package appdeploy

import (
	"bytes"
	"context"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"time"

	"golang.org/x/sys/windows/svc"
	"golang.org/x/sys/windows/svc/mgr"
)

// installUnit 注册 Windows 服务；服务宿主意为 cardo-agent app-shim。
func installUnit(ctx context.Context, item processMeta) error {
	exe, err := os.Executable()
	if err != nil {
		return fmt.Errorf("定位代理可执行文件失败: %w", err)
	}

	args := buildShimArgs(item)
	manager, err := mgr.Connect()
	if err != nil {
		return fmt.Errorf("连接 Windows 服务管理器失败: %w", err)
	}
	defer manager.Disconnect()

	// 重建服务，确保命令行参数与工作目录跟随最新修订。
	if existing, openErr := manager.OpenService(item.Unit); openErr == nil {
		_, _ = existing.Control(svc.Stop)
		_ = existing.Delete()
		existing.Close()
		time.Sleep(500 * time.Millisecond)
	}

	startType := uint32(mgr.StartManual)
	if item.EnableOnBoot {
		startType = uint32(mgr.StartAutomatic)
	}

	config := mgr.Config{
		DisplayName: item.Name,
		Description: "Cardo 原生程序：" + item.Alias,
		StartType:   startType,
	}

	service, err := manager.CreateService(item.Unit, exe, config, args...)
	if err != nil {
		return fmt.Errorf("注册 Windows 服务失败: %w", err)
	}
	defer service.Close()

	_ = service.SetRecoveryActions([]mgr.RecoveryAction{
		{Type: mgr.ServiceRestart, Delay: 5 * time.Second},
	}, 3600)

	return nil
}

func buildShimArgs(item processMeta) []string {
	logSize := item.LogMaxSizeMB
	if logSize <= 0 {
		logSize = 50
	}
	logFiles := item.LogMaxFiles
	if logFiles <= 0 {
		logFiles = 3
	}
	restartDelay := item.RestartDelaySec
	if restartDelay <= 0 {
		restartDelay = 5
	}

	args := []string{
		"app-shim",
		"--name", item.Unit,
		"--log-dir", item.LogDir,
		"--workdir", item.WorkDir,
		"--env-file", item.EnvFile,
		"--restart", item.RestartPolicy,
		"--restart-delay", strconv.Itoa(restartDelay),
		"--log-max-mb", strconv.Itoa(logSize),
		"--log-max-files", strconv.Itoa(logFiles),
		"--",
		item.Exe,
	}
	return append(args, item.Args...)
}

func startUnit(ctx context.Context, unit string) error {
	service, manager, err := openService(unit)
	if err != nil {
		return err
	}
	defer manager.Disconnect()
	defer service.Close()

	if status, queryErr := service.Query(); queryErr == nil && status.State == svc.Running {
		return nil
	}

	if err := service.Start(); err != nil {
		return fmt.Errorf("启动 Windows 服务 %s 失败: %w", unit, err)
	}

	deadline := time.Now().Add(15 * time.Second)
	for time.Now().Before(deadline) {
		if status, queryErr := service.Query(); queryErr == nil && status.State == svc.Running {
			return nil
		}

		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(300 * time.Millisecond):
		}
	}

	return fmt.Errorf("Windows 服务 %s 未在 15 秒内启动", unit)
}

func stopUnit(ctx context.Context, unit string) error {
	service, manager, err := openService(unit)
	if err != nil {
		return err
	}
	defer manager.Disconnect()
	defer service.Close()

	status, err := service.Query()
	if err != nil {
		return fmt.Errorf("查询 Windows 服务 %s 失败: %w", unit, err)
	}

	if status.State == svc.Stopped {
		return nil
	}

	if _, err := service.Control(svc.Stop); err != nil {
		return fmt.Errorf("停止 Windows 服务 %s 失败: %w", unit, err)
	}

	deadline := time.Now().Add(20 * time.Second)
	for time.Now().Before(deadline) {
		if status, queryErr := service.Query(); queryErr == nil && status.State == svc.Stopped {
			return nil
		}

		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(300 * time.Millisecond):
		}
	}

	return fmt.Errorf("Windows 服务 %s 未在 20 秒内停止", unit)
}

func restartUnit(ctx context.Context, unit string) error {
	if err := stopUnit(ctx, unit); err != nil {
		return err
	}
	return startUnit(ctx, unit)
}

func removeUnit(ctx context.Context, unit string) error {
	service, manager, err := openService(unit)
	if err != nil {
		return nil
	}
	defer manager.Disconnect()
	defer service.Close()

	_ = stopUnit(ctx, unit)
	if err := service.Delete(); err != nil {
		return fmt.Errorf("删除 Windows 服务 %s 失败: %w", unit, err)
	}

	return nil
}

func unitStatus(ctx context.Context, unit string) (bool, int64, error) {
	service, manager, err := openService(unit)
	if err != nil {
		return false, 0, err
	}
	defer manager.Disconnect()
	defer service.Close()

	status, err := service.Query()
	if err != nil {
		return false, 0, fmt.Errorf("查询 Windows 服务 %s 失败: %w", unit, err)
	}

	running := status.State == svc.Running || status.State == svc.StartPending
	return running, 0, nil
}

func openUnitLogs(ctx context.Context, item processMeta, tail int) (io.ReadCloser, error) {
	path := filepath.Join(item.LogDir, item.Unit+".log")
	return tailFile(path, tail)
}

func openService(unit string) (*mgr.Service, *mgr.Mgr, error) {
	manager, err := mgr.Connect()
	if err != nil {
		return nil, nil, fmt.Errorf("连接 Windows 服务管理器失败: %w", err)
	}

	service, err := manager.OpenService(unit)
	if err != nil {
		manager.Disconnect()
		return nil, nil, fmt.Errorf("打开 Windows 服务 %s 失败: %w", unit, err)
	}

	return service, manager, nil
}

// tailFile 读取文件末尾的若干行；最多回读 4MiB，避免大日志整段入内存。
func tailFile(path string, tail int) (io.ReadCloser, error) {
	if tail < 1 {
		tail = 200
	}

	file, err := os.Open(path)
	if err != nil {
		if os.IsNotExist(err) {
			return io.NopCloser(strings.NewReader("")), nil
		}
		return nil, fmt.Errorf("读取应用日志失败: %w", err)
	}
	defer file.Close()

	info, err := file.Stat()
	if err != nil {
		return nil, fmt.Errorf("读取应用日志失败: %w", err)
	}

	const maxTailBytes = 4 << 20
	start := info.Size() - maxTailBytes
	if start < 0 {
		start = 0
	}

	if _, err := file.Seek(start, io.SeekStart); err != nil {
		return nil, fmt.Errorf("读取应用日志失败: %w", err)
	}

	data, err := io.ReadAll(io.LimitReader(file, maxTailBytes))
	if err != nil {
		return nil, fmt.Errorf("读取应用日志失败: %w", err)
	}

	lines := bytes.Split(data, []byte("\n"))
	if len(lines) > tail {
		lines = lines[len(lines)-tail:]
	}

	return io.NopCloser(bytes.NewReader(bytes.Join(lines, []byte("\n")))), nil
}
