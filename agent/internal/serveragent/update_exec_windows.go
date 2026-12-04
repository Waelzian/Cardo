//go:build windows

package serveragent

import "errors"

func replaceInPlace(exe, source string) error {
	return errors.New("windows 使用独立 helper 替换")
}

func restoreBackup(exe string) {}

func execSelf(exe string) error {
	return errors.New("windows 使用独立 helper 替换")
}
