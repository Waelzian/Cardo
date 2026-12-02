//go:build windows

package serveragent

import (
	"fmt"
	"os"
	"path/filepath"
	"strings"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

// validatePlatformPath 拒绝 Win32 会重新解释的路径形态：
// 段尾空格/点、段内冒号、保留设备名与 \\?\ 前缀。否则 `C:/data/.. /` 会被 Win32 解析为 `C:\`。
func validatePlatformPath(path string) error {
	if strings.HasPrefix(path, `\\?\`) || strings.HasPrefix(path, `\\.\`) {
		return fmt.Errorf("路径不允许使用设备命名空间前缀")
	}

	volume := filepath.VolumeName(path)
	rest := strings.TrimPrefix(path, volume)

	for _, segment := range strings.FieldsFunc(rest, func(r rune) bool {
		return r == '\\' || r == '/'
	}) {
		if segment == "" || segment == "." || segment == ".." {
			continue
		}

		if strings.HasSuffix(segment, " ") || strings.HasSuffix(segment, ".") {
			return fmt.Errorf("路径段不允许以空格或点结尾: %q", segment)
		}

		if strings.Contains(segment, ":") {
			return fmt.Errorf("路径段不允许包含冒号: %q", segment)
		}

		if isReservedDeviceName(segment) {
			return fmt.Errorf("路径不允许使用 Windows 保留设备名: %q", segment)
		}
	}

	return nil
}

// normalizePlatformPath 把裸盘符 `C:` 规范为 `C:\`，便于后续按绝对路径处理。
func normalizePlatformPath(path string) string {
	if len(path) == 2 && path[1] == ':' {
		if c := path[0]; (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') {
			return path + `\`
		}
	}

	return path
}

func isVirtualRootPlatform(path string) bool {
	trimmed := strings.TrimSpace(path)
	return trimmed == "" || trimmed == "/" || trimmed == `\`
}

// virtualRootEntries 把 "/" 映射为当前机器可见的盘符列表。
func virtualRootEntries() []*agentv1.FileEntry {
	entries := make([]*agentv1.FileEntry, 0, 26)

	for letter := 'A'; letter <= 'Z'; letter++ {
		root := string(letter) + `:\`
		info, err := os.Stat(root)
		if err != nil || !info.IsDir() {
			continue
		}

		entries = append(entries, &agentv1.FileEntry{
			Name:        string(letter) + ":",
			Path:        string(letter) + ":",
			IsDirectory: true,
			Mode:        info.Mode().String(),
		})
	}

	return entries
}

func isReservedDeviceName(segment string) bool {
	name := segment
	if index := strings.IndexByte(name, '.'); index >= 0 {
		name = name[:index]
	}
	name = strings.ToUpper(strings.TrimRight(name, " "))

	switch name {
	case "CON", "PRN", "AUX", "NUL":
		return true
	}

	if len(name) == 4 && (strings.HasPrefix(name, "COM") || strings.HasPrefix(name, "LPT")) {
		return name[3] >= '0' && name[3] <= '9'
	}

	return false
}
