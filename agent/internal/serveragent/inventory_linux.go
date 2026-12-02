//go:build linux

package serveragent

import (
	"context"
	"fmt"
	"strings"

	"github.com/coreos/go-systemd/v22/dbus"
)

func listServices(ctx context.Context) ([]serviceEntry, bool, error) {
	conn, err := dbus.NewSystemConnectionContext(ctx)
	if err != nil {
		return nil, false, fmt.Errorf("连接 systemd 失败: %w", err)
	}
	defer conn.Close()

	units, err := conn.ListUnitsContext(ctx)
	if err != nil {
		return nil, false, fmt.Errorf("读取 systemd 单元失败: %w", err)
	}

	services := make([]serviceEntry, 0, len(units))
	truncated := false
	for _, unit := range units {
		if !strings.HasSuffix(unit.Name, ".service") {
			continue
		}

		if len(services) >= 500 {
			truncated = true
			break
		}

		services = append(services, serviceEntry{
			Name:        unit.Name,
			DisplayName: unit.Description,
			Status:      normalizeSystemdState(unit.ActiveState),
			Description: unit.SubState,
		})
	}

	return services, truncated, nil
}

func normalizeSystemdState(state string) string {
	switch state {
	case "active":
		return "running"
	case "inactive":
		return "stopped"
	case "failed":
		return "failed"
	default:
		return "unknown"
	}
}

func controlService(ctx context.Context, action, name string) (string, error) {
	if err := validateUnitName(name); err != nil {
		return "", err
	}

	conn, err := dbus.NewSystemConnectionContext(ctx)
	if err != nil {
		return "", fmt.Errorf("连接 systemd 失败: %w", err)
	}
	defer conn.Close()

	resultCh := make(chan string, 1)
	var job int
	switch action {
	case "start":
		job, err = conn.StartUnitContext(ctx, name, "replace", resultCh)
	case "stop":
		job, err = conn.StopUnitContext(ctx, name, "replace", resultCh)
	case "restart":
		job, err = conn.RestartUnitContext(ctx, name, "replace", resultCh)
	default:
		return "", fmt.Errorf("不支持的服务动作: %s", action)
	}
	if err != nil {
		return "", fmt.Errorf("%s %s 失败: %w", action, name, err)
	}
	_ = job

	select {
	case <-ctx.Done():
		return "", ctx.Err()
	case result := <-resultCh:
		if result != "done" {
			return result, fmt.Errorf("systemd 任务结果: %s", result)
		}
	}

	return "done", nil
}

func validateUnitName(name string) error {
	if name == "" || len(name) > 255 {
		return fmt.Errorf("非法的服务名")
	}

	for _, char := range name {
		switch {
		case char >= 'a' && char <= 'z':
		case char >= 'A' && char <= 'Z':
		case char >= '0' && char <= '9':
		case char == '.', char == '_', char == '-', char == '@', char == ':':
		default:
			return fmt.Errorf("服务名包含非法字符")
		}
	}

	return nil
}
