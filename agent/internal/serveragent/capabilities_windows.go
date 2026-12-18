//go:build windows

package serveragent

import (
	"context"

	"github.com/UserExistsError/conpty"
	"golang.org/x/sys/windows"
)

func processesAvailable() bool {
	return false
}

func terminalAvailable() bool {
	return conpty.IsConPtyAvailable()
}

func systemdAvailable(context.Context) bool {
	return false
}

func cronAvailable() bool {
	return false
}

func logFollowAvailable() bool {
	return false
}

func processDeployAvailable() bool {
	return windows.GetCurrentProcessToken().IsElevated()
}
