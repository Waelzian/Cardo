//go:build !windows

package main

import "fmt"

// runAppShim 仅用于 Windows 服务宿主；Linux 由 systemd 直接拉起目标程序。
func runAppShim(_ []string) error {
	return fmt.Errorf("app-shim 只支持 Windows")
}
