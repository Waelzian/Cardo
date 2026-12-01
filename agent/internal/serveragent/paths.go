package serveragent

import (
	"fmt"
	"os"
	"path/filepath"
	"strings"
)

// resolveRead 在配置了白名单根目录时限制读取；未配置时允许任意绝对路径只读浏览。
func resolveRead(roots []string, path string) (string, error) {
	return resolve(roots, path, false)
}

// resolveWrite 要求必须配置根目录，并确保目标（含符号链接解析后）不越出根目录。
func resolveWrite(roots []string, path string) (string, error) {
	if len(roots) == 0 {
		return "", fmt.Errorf("服务器未配置允许的根目录，禁止文件写操作")
	}

	return resolve(roots, path, true)
}

func resolve(roots []string, path string, requireRoot bool) (string, error) {
	if path == "" || strings.ContainsRune(path, 0) {
		return "", fmt.Errorf("路径不合法")
	}
	if !filepath.IsAbs(path) {
		return "", fmt.Errorf("路径必须是绝对路径")
	}

	clean := filepath.Clean(path)
	if requireRoot && (filepath.Dir(clean) == clean || matchesRoot(roots, clean)) {
		return "", fmt.Errorf("禁止对根目录本身执行写操作")
	}

	resolved, err := resolveLoose(clean)
	if err != nil {
		return "", fmt.Errorf("解析路径失败: %w", err)
	}

	if len(roots) == 0 {
		if requireRoot {
			return "", fmt.Errorf("服务器未配置允许的根目录")
		}
		return resolved, nil
	}

	for _, root := range roots {
		if strings.TrimSpace(root) == "" {
			continue
		}

		resolvedRoot := filepath.Clean(root)
		if evaluated, err := filepath.EvalSymlinks(resolvedRoot); err == nil {
			resolvedRoot = evaluated
		}

		if isWithin(resolvedRoot, resolved) {
			return resolved, nil
		}
	}

	return "", fmt.Errorf("路径不在允许的根目录内")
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

func isWithin(root, target string) bool {
	relative, err := filepath.Rel(root, target)
	if err != nil {
		return false
	}

	if relative == "." || relative == "" {
		return true
	}

	separator := string(os.PathSeparator)
	return relative != ".." &&
		!strings.HasPrefix(relative, ".."+separator) &&
		!filepath.IsAbs(relative)
}

func matchesRoot(roots []string, path string) bool {
	for _, root := range roots {
		if strings.TrimSpace(root) == "" {
			continue
		}

		candidate := filepath.Clean(root)
		if candidate == path {
			return true
		}

		if evaluated, err := filepath.EvalSymlinks(candidate); err == nil && evaluated == path {
			return true
		}
	}

	return false
}
