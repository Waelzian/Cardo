//go:build !linux && !windows

package serveragent

import "context"

func processesAvailable() bool {
	return false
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
	return false
}
