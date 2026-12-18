// Package runtime 定义网关代理的运行时 SPI：探测、配置读写、插件安装、
// 监听应用与重载。具体提供者（podman/docker）在子包中实现。
package runtime

import (
	"context"
	"errors"
	"fmt"
	"sort"
	"strings"

	"cardo-agent/internal/api"
	"cardo-agent/internal/apisixtpl"
	"cardo-agent/internal/pluginpkg"
)

const (
	KindPodman = "container.podman"
	KindDocker = "container.docker"
	KindAuto   = "auto"
)

// 操作名用于能力清单与命令预检；控制面按 operations 判断能否下发命令。
const (
	OperationPluginInstall = "plugin.install"
	OperationPluginRemove  = "plugin.remove"
	OperationPluginVerify  = "plugin.verify"
	OperationConfigRead    = "config.read"
	OperationConfigWrite   = "config.write"
	OperationListeners     = "listeners.apply"
	OperationReload        = "reload"
	OperationRestart       = "restart"
	OperationMetrics       = "metrics.describe"
)

// ReasonError 带原因码的运行时错误；代理与面板都依赖原因码而不是自由文本。
type ReasonError struct {
	Code    string
	Message string
	Details map[string]any
}

func (e *ReasonError) Error() string {
	if len(e.Details) == 0 {
		return e.Code + ": " + e.Message
	}

	keys := make([]string, 0, len(e.Details))
	for key := range e.Details {
		keys = append(keys, key)
	}
	sort.Strings(keys)

	parts := make([]string, 0, len(keys))
	for _, key := range keys {
		parts = append(parts, fmt.Sprintf("%s=%v", key, e.Details[key]))
	}
	return e.Code + ": " + e.Message + " (" + strings.Join(parts, ", ") + ")"
}

func NewReason(code, message string, details map[string]any) *ReasonError {
	return &ReasonError{Code: code, Message: message, Details: details}
}

// Code 提取错误的原因码；未知错误统一为 runtime_error。
func Code(err error) string {
	if err == nil {
		return ""
	}

	var reason *ReasonError
	if errors.As(err, &reason) {
		return reason.Code
	}
	return "runtime_error"
}

// Runtime 是网关实例所在的运行时。所有写操作都必须先通过 Manifest 的
// operations/writable 自检，失败时返回原因码。
type Runtime interface {
	Kind() string
	Manifest() (*Manifest, error)
	ReadConfig() ([]byte, error)
	WriteConfig(ctx context.Context, doc *apisixtpl.Document) error
	InstallPlugin(ctx context.Context, pkg *pluginpkg.Package, knownHTTP, knownStream []string) ([]api.Step, error)
	UninstallPlugin(ctx context.Context, name string, stream bool) ([]api.Step, error)
	RollbackPlugin(ctx context.Context, name string, stream bool) ([]api.Step, error)
	VerifyPlugin(ctx context.Context, name string, stream bool) ([]api.Step, error)
	ApplyStreamProfile(ctx context.Context, listeners []api.Listener) ([]api.Step, error)
	EnsureListeners(listeners []api.Listener) error
	RollbackStreamProfile(ctx context.Context) ([]api.Step, error)
	Reload(ctx context.Context) ([]api.Step, error)
	Restart(ctx context.Context) ([]api.Step, error)
}

// NormalizeKind 把旧配置里的 podman/docker 归一为带命名空间的 kind。
func NormalizeKind(value string) string {
	switch strings.ToLower(strings.TrimSpace(value)) {
	case "", KindAuto:
		return KindAuto
	case "podman", "container.podman":
		return KindPodman
	case "docker", "container.docker":
		return KindDocker
	default:
		return strings.ToLower(strings.TrimSpace(value))
	}
}

// BinaryName 返回容器 CLI 的可执行文件名。
func BinaryName(kind string) string {
	if NormalizeKind(kind) == KindDocker {
		return "docker"
	}
	return "podman"
}
