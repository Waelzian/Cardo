package serveragent

import (
	"fmt"
	"path/filepath"
	"runtime"
	"strings"
)

// allowedRoots 是代理配置的文件根目录白名单；为空时拒绝一切文件访问。
// 一个代理进程只服务一台服务器，因此在进程内保存一次即可。
var allowedRoots []string

// SetAllowedRoots 校验并规范化根目录；根目录必须存在且为绝对路径。
func SetAllowedRoots(roots []string) error {
	normalized := make([]string, 0, len(roots))

	for _, raw := range roots {
		value := strings.TrimSpace(raw)
		if value == "" {
			continue
		}

		path := normalizePlatformPath(value)
		if !filepath.IsAbs(path) {
			return fmt.Errorf("文件根目录必须是绝对路径：%s", value)
		}

		if err := validatePlatformPath(path); err != nil {
			return fmt.Errorf("文件根目录不合法 %s：%w", value, err)
		}

		resolved, err := filepath.EvalSymlinks(filepath.Clean(path))
		if err != nil {
			return fmt.Errorf("文件根目录不可用 %s：%w", value, err)
		}

		normalized = append(normalized, filepath.Clean(resolved))
	}

	allowedRoots = normalized
	return nil
}

// ensureWithinRoots 判定解析后的真实路径是否位于任一白名单根目录内。
func ensureWithinRoots(resolved string) error {
	if len(allowedRoots) == 0 {
		return fmt.Errorf("未配置文件根目录，拒绝访问")
	}

	for _, root := range allowedRoots {
		base := root
		target := resolved

		// Windows 路径大小写不敏感；避免同一目录因大小写差异被拒绝。
		if runtime.GOOS == "windows" {
			base = strings.ToLower(base)
			target = strings.ToLower(target)
		}

		rel, err := filepath.Rel(base, target)
		if err != nil {
			continue
		}

		if rel == "." {
			return nil
		}

		if rel == ".." || strings.HasPrefix(rel, ".."+string(filepath.Separator)) {
			continue
		}

		return nil
	}

	return fmt.Errorf("路径不在允许的文件根目录内")
}

// resolveRead 规范化绝对路径并解析符号链接；是否允许访问由能力开关在调用方判定。
func resolveRead(path string) (string, error) {
	return resolve(path)
}

// resolveWrite 在读写共用的规范化之上，额外拒绝文件系统根与盘符根。
func resolveWrite(path string) (string, error) {
	clean, err := resolve(path)
	if err != nil {
		return "", err
	}

	if filepath.Dir(clean) == clean {
		return "", fmt.Errorf("禁止对根目录本身执行写操作")
	}

	if filepath.Base(clean) == "." || filepath.Base(clean) == string(filepath.Separator) {
		return "", fmt.Errorf("禁止对根目录本身执行写操作")
	}

	return clean, nil
}

func resolve(path string) (string, error) {
	if path == "" || strings.ContainsRune(path, 0) {
		return "", fmt.Errorf("路径不合法")
	}

	path = normalizePlatformPath(path)
	if !filepath.IsAbs(path) {
		return "", fmt.Errorf("路径必须是绝对路径")
	}

	// Win32 会在 API 层剥离段尾空格与点；必须在 Clean 前后各校验一次。
	if err := validatePlatformPath(path); err != nil {
		return "", err
	}

	clean := filepath.Clean(path)
	if err := validatePlatformPath(clean); err != nil {
		return "", err
	}

	resolved, err := resolveLoose(clean)
	if err != nil {
		return "", fmt.Errorf("解析路径失败: %w", err)
	}

	// 符号链接解析后再校验一次，避免链接目标落入 Win32 会重新解释的形态。
	if err := validatePlatformPath(resolved); err != nil {
		return "", err
	}

	if err := ensureWithinRoots(resolved); err != nil {
		return "", err
	}

	return resolved, nil
}

// resolveLoose 解析已存在部分的符号链接，并把尚不存在的尾部原样拼回。
func resolveLoose(path string) (string, error) {
	current := path
	tail := ""

	for {
		resolved, err := filepath.EvalSymlinks(current)
		if err == nil {
			if tail == "" {
				return resolved, nil
			}
			return filepath.Join(resolved, tail), nil
		}

		parent := filepath.Dir(current)
		if parent == current {
			return "", err
		}

		tail = filepath.Join(filepath.Base(current), tail)
		current = parent
	}
}

// isVirtualRoot 判断是否为平台虚拟根：Windows 的 "/" 映射为盘符列表，Unix 不是虚拟根。
func isVirtualRoot(path string) bool {
	return isVirtualRootPlatform(path)
}
