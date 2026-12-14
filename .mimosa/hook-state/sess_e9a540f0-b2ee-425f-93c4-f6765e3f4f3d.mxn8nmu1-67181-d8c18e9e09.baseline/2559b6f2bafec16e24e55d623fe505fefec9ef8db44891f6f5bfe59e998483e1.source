//go:build !windows

package serveragent

import (
	"os"
	"syscall"
)

// replaceInPlace 在 Unix 上原子替换运行中的二进制；旧文件 inode 仍被当前进程占用。
func replaceInPlace(exe, source string) error {
	if err := copyFile(exe, exe+".bak"); err != nil {
		return err
	}

	if err := os.Rename(source, exe); err != nil {
		return err
	}

	return os.Chmod(exe, 0o755)
}

func restoreBackup(exe string) {
	_ = os.Rename(exe+".bak", exe)
	_ = os.Chmod(exe, 0o755)
}

func execSelf(exe string) error {
	return syscall.Exec(exe, os.Args, os.Environ())
}
