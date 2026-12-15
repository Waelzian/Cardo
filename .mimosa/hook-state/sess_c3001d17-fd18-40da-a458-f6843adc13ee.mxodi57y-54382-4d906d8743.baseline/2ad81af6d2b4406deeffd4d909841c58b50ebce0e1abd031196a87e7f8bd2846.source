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
	case "reload":
		job, err = conn.ReloadUnitContext(ctx, name, "replace", resultCh)
	case "enable":
		_, _, err := conn.EnableUnitFilesContext(ctx, []string{name}, false, true)
		if err != nil {
			return "", fmt.Errorf("设置开机自启失败: %w", err)
		}
		return "enabled", nil
	case "disable":
		_, err := conn.DisableUnitFilesContext(ctx, []string{name}, false)
		if err != nil {
			return "", fmt.Errorf("取消开机自启失败: %w", err)
		}
		return "disabled", nil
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

func serviceDetail(ctx context.Context, name string) (*serviceDetailEntry, error) {
	if err := validateUnitName(name); err != nil {
		return nil, err
	}

	conn, err := dbus.NewSystemConnectionContext(ctx)
	if err != nil {
		return nil, fmt.Errorf("连接 systemd 失败: %w", err)
	}
	defer conn.Close()

	properties, err := conn.GetUnitPropertiesContext(ctx, name)
	if err != nil {
		return nil, fmt.Errorf("读取服务属性失败: %w", err)
	}

	detail := &serviceDetailEntry{
		Name:          name,
		Description:   stringProperty(properties, "Description"),
		ActiveState:   stringProperty(properties, "ActiveState"),
		SubState:      stringProperty(properties, "SubState"),
		UnitFileState: stringProperty(properties, "UnitFileState"),
		MainPID:       int32(uintProperty(properties, "MainPID")),
		MemoryBytes:   uintProperty(properties, "MemoryCurrent"),
		Fragment:      stringProperty(properties, "FragmentPath"),
	}

	if detail.MemoryBytes == ^uint64(0) {
		detail.MemoryBytes = 0
	}

	return detail, nil
}

func stringProperty(properties map[string]interface{}, key string) string {
	if value, ok := properties[key]; ok {
		if text, ok := value.(string); ok {
			return text
		}
	}

	return ""
}

func uintProperty(properties map[string]interface{}, key string) uint64 {
	if value, ok := properties[key]; ok {
		if number, ok := value.(uint64); ok {
			return number
		}
	}

	return 0
}
