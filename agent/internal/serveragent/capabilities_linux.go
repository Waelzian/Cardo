//go:build linux

package serveragent

import (
	"context"
	"os"
	"os/exec"
	"time"

	"github.com/coreos/go-systemd/v22/dbus"
	"golang.org/x/sys/unix"
)

func processesAvailable() bool {
	return true
}

func terminalAvailable() bool {
	return true
}

func systemdAvailable(ctx context.Context) bool {
	probeCtx, cancel := context.WithTimeout(ctx, time.Second)
	defer cancel()

	conn, err := dbus.NewSystemConnectionContext(probeCtx)
	if err != nil {
		return false
	}
	defer conn.Close()

	_, err = conn.ListUnitsContext(probeCtx)
	return err == nil
}

func cronAvailable() bool {
	info, err := os.Stat(cronDirectory)
	if err != nil || !info.IsDir() {
		return false
	}

	return unix.Access(cronDirectory, unix.W_OK) == nil
}

func logFollowAvailable() bool {
	for _, binary := range []string{"journalctl", "tail"} {
		if _, err := exec.LookPath(binary); err == nil {
			return true
		}
	}

	return false
}

func processDeployAvailable() bool {
	if os.Geteuid() != 0 {
		return false
	}

	if unix.Access("/etc/systemd/system", unix.W_OK) != nil {
		return false
	}

	return systemdAvailable(context.Background())
}
