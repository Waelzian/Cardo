//go:build windows

package serveragent

import (
	"context"
	"fmt"
	"sync"
	"time"

	"golang.org/x/sys/windows/svc"
	"golang.org/x/sys/windows/svc/mgr"
)

// 服务枚举要逐个打开最多 300 个句柄；缓存 2 分钟，明显减少重复枚举。
var servicesCache struct {
	mu        sync.Mutex
	at        time.Time
	services  []serviceEntry
	truncated bool
	err       error
}

func listServices(ctx context.Context) ([]serviceEntry, bool, error) {
	servicesCache.mu.Lock()
	defer servicesCache.mu.Unlock()

	if !servicesCache.at.IsZero() && time.Since(servicesCache.at) < 2*time.Minute {
		return servicesCache.services, servicesCache.truncated, servicesCache.err
	}

	services, truncated, err := refreshServices(ctx)
	if err == nil {
		servicesCache.at = time.Now()
		servicesCache.services = services
		servicesCache.truncated = truncated
		servicesCache.err = nil
	} else {
		servicesCache.err = err
	}

	return services, truncated, err
}

func refreshServices(ctx context.Context) ([]serviceEntry, bool, error) {
	manager, err := mgr.Connect()
	if err != nil {
		return nil, false, fmt.Errorf("连接服务管理器失败: %w", err)
	}
	defer manager.Disconnect()

	names, err := manager.ListServices()
	if err != nil {
		return nil, false, fmt.Errorf("列出服务失败: %w", err)
	}

	truncated := len(names) > 300
	services := make([]serviceEntry, 0, len(names))
	for _, name := range names {
		if len(services) >= 300 {
			break
		}

		entry := serviceEntry{Name: name, Status: "unknown"}
		service, err := manager.OpenService(name)
		if err != nil {
			services = append(services, entry)
			continue
		}

		if config, err := service.Config(); err == nil {
			entry.DisplayName = config.DisplayName
			entry.Description = config.Description
		}

		if status, err := service.Query(); err == nil {
			entry.Status = stateName(status.State)
		}

		service.Close()
		services = append(services, entry)
	}

	return services, truncated, nil
}

func controlService(ctx context.Context, action, name string) (string, error) {
	if err := validateServiceName(name); err != nil {
		return "", err
	}

	manager, err := mgr.Connect()
	if err != nil {
		return "", fmt.Errorf("连接服务管理器失败: %w", err)
	}
	defer manager.Disconnect()

	service, err := manager.OpenService(name)
	if err != nil {
		return "", fmt.Errorf("打开服务 %s 失败: %w", name, err)
	}
	defer service.Close()

	switch action {
	case "start":
		if err := service.Start(); err != nil {
			return "", fmt.Errorf("启动服务失败: %w", err)
		}
		return "started", nil

	case "stop":
		if _, err := service.Control(svc.Stop); err != nil {
			return "", fmt.Errorf("停止服务失败: %w", err)
		}
		return waitState(ctx, service, svc.Stopped, "stopped")

	case "restart":
		status, err := service.Query()
		if err != nil {
			return "", err
		}

		if status.State != svc.Stopped {
			if _, err := service.Control(svc.Stop); err != nil {
				return "", fmt.Errorf("停止服务失败: %w", err)
			}
			if _, err := waitState(ctx, service, svc.Stopped, "stopped"); err != nil {
				return "", err
			}
		}

		if err := service.Start(); err != nil {
			return "", fmt.Errorf("启动服务失败: %w", err)
		}
		return "restarted", nil

	case "reload", "enable", "disable":
		return "", fmt.Errorf("not_supported: Windows 不支持 %s 动作", action)

	default:
		return "", fmt.Errorf("不支持的服务动作: %s", action)
	}
}

// serviceDetail 的 systemd 语义在 Windows 上没有对应物，明确返回 not_supported。
func serviceDetail(context.Context, string) (*serviceDetailEntry, error) {
	return nil, fmt.Errorf("not_supported: Windows 不支持 systemd 服务详情")
}

func waitState(ctx context.Context, service *mgr.Service, target svc.State, label string) (string, error) {
	deadline := time.Now().Add(20 * time.Second)

	for time.Now().Before(deadline) {
		status, err := service.Query()
		if err != nil {
			return "", err
		}
		if status.State == target {
			return label, nil
		}

		select {
		case <-ctx.Done():
			return "", ctx.Err()
		case <-time.After(300 * time.Millisecond):
		}
	}

	return "", fmt.Errorf("等待服务进入 %s 状态超时", label)
}

func validateServiceName(name string) error {
	if name == "" || len(name) > 255 {
		return &agentError{code: "invalid_request", message: "非法的服务名"}
	}

	for _, char := range name {
		switch {
		case char >= 'a' && char <= 'z':
		case char >= 'A' && char <= 'Z':
		case char >= '0' && char <= '9':
		case char == '.', char == '_', char == '-', char == '$':
		default:
			return &agentError{code: "invalid_request", message: "服务名包含非法字符"}
		}
	}

	return nil
}

func stateName(state svc.State) string {
	switch state {
	case svc.Running:
		return "running"
	case svc.Stopped:
		return "stopped"
	case svc.Paused:
		return "stopped"
	default:
		return "unknown"
	}
}
