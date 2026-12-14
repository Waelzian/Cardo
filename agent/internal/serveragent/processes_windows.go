//go:build windows

package serveragent

import (
	"context"
	"fmt"
)

func listHostProcesses(context.Context, int, string) ([]processEntry, []listenPortEntry, bool, error) {
	return nil, nil, false, fmt.Errorf("not_supported: Windows 暂不支持进程与端口采集")
}

func signalProcess(int32, string) error {
	return fmt.Errorf("not_supported: Windows 暂不支持向进程发送信号")
}
