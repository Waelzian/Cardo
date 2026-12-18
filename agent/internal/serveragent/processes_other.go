//go:build !linux && !windows

package serveragent

import "context"

func listHostProcesses(context.Context, int, string) ([]processEntry, []listenPortEntry, bool, error) {
	return nil, nil, false, &agentError{code: "not_supported", message: "当前平台不支持进程与端口采集"}
}

func signalProcess(int32, string) error {
	return &agentError{code: "not_supported", message: "当前平台不支持向进程发送信号"}
}
