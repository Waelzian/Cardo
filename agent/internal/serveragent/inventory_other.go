//go:build !linux && !windows

package serveragent

import "context"

func listServices(context.Context) ([]serviceEntry, bool, error) {
	return nil, false, &agentError{code: "not_supported", message: "当前平台不支持服务管理"}
}

func controlService(context.Context, string, string) (string, error) {
	return "", &agentError{code: "not_supported", message: "当前平台不支持服务管理"}
}

func serviceDetail(context.Context, string) (*serviceDetailEntry, error) {
	return nil, &agentError{code: "not_supported", message: "当前平台不支持服务详情"}
}
