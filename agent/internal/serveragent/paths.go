package serveragent

import (
	"fmt"
	"os"
	"path/filepath"
	"runtime"
	"strings"
)

// allowedRootEntry 同时保留配置路径与解析符号链接后的真实路径：
// 配置路径用于匹配用户请求，真实路径用于 os.OpenRoot 与相对路径计算。
type allowedRootEntry struct {
	configured string
	resolved   string
}

// allowedRoots 是代理配置的文件根目录白名单；为空时拒绝一切文件访问。
// 一个代理进程只服务一台服务器，因此在进程内保存一次即可。
var allowedRoots []allowedRootEntry

// SetAllowedRoots 校验并规范化根目录；根目录必须存在且为绝对路径。
func SetAllowedRoots(roots []string) error {
	normalized := make([]allowedRootEntry, 0, len(roots))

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

		configured := filepath.Clean(path)
		if err := validatePlatformPath(configured); err != nil {
			return fmt.Errorf("文件根目录不合法 %s：%w", value, err)
		}

		resolved, err := filepath.EvalSymlinks(configured)
		if err != nil {
			return fmt.Errorf("文件根目录不可用 %s：%w", value, err)
		}

		resolved = filepath.Clean(resolved)

		normalized = append(normalized, allowedRootEntry{
			configured: configured,
			resolved:   resolved,
		})
	}

	allowedRoots = normalized
	return nil
}

func hasAllowedRoots() bool {
	return len(allowedRoots) > 0
}

func allowedRootCount() int {
	return len(allowedRoots)
}

// rootHandle 把一次文件访问固定到某个允许根目录上。
// 后续所有操作都通过 os.Root 完成，由操作系统保证路径不会在检查后被符号链接换出根目录。
type rootHandle struct {
	root *os.Root
	rel  string
	path string
	base string
}

func (h *rootHandle) Close() error { return h.root.Close() }

// openRootedRead 打开只读访问句柄；路径必须位于允许根目录内。
func openRootedRead(path string) (*rootHandle, error) {
	return openRooted(path, false)
}

// openRootedWrite 打开写访问句柄，并拒绝根目录本身。
func openRootedWrite(path string) (*rootHandle, error) {
	return openRooted(path, true)
}

func openRooted(path string, write bool) (*rootHandle, error) {
	if path == "" || strings.ContainsRune(path, 0) {
		return nil, fmt.Errorf("路径不合法")
	}

	normalized := normalizePlatformPath(path)
	if !filepath.IsAbs(normalized) {
		return nil, fmt.Errorf("路径必须是绝对路径")
	}

	// Win32 会在 API 层剥离段尾空格与点；必须在 Clean 前后各校验一次。
	if err := validatePlatformPath(normalized); err != nil {
		return nil, err
	}

	clean := filepath.Clean(normalized)
	if err := validatePlatformPath(clean); err != nil {
		return nil, err
	}

	base, rel, err := locateRoot(clean)
	if err != nil {
		return nil, err
	}

	if write && (rel == "." || rel == "") {
		return nil, fmt.Errorf("禁止对根目录本身执行写操作")
	}

	root, err := os.OpenRoot(base)
	if err != nil {
		return nil, fmt.Errorf("打开文件根目录失败: %w", err)
	}

	return &rootHandle{root: root, rel: rel, path: clean, base: base}, nil
}

// locateRoot 同时匹配配置路径与解析后的真实路径，选择最长路径段前缀。
// 返回的 base 始终是解析后的真实根目录，供 os.OpenRoot 打开；
// 符号链接逃逸仍由 os.Root 在每次操作时判定。
func locateRoot(clean string) (string, string, error) {
	if len(allowedRoots) == 0 {
		return "", "", fmt.Errorf("未配置文件根目录，拒绝访问")
	}

	target := splitPathSegments(clean)
	bestBase := ""
	bestRel := ""
	bestSegments := -1

	for _, root := range allowedRoots {
		candidates := []struct {
			matchPath   string
			resolvedDir string
		}{
			{matchPath: root.configured, resolvedDir: root.resolved},
			{matchPath: root.resolved, resolvedDir: root.resolved},
		}

		for _, candidate := range candidates {
			baseSegments := splitPathSegments(candidate.matchPath)
			if len(baseSegments) > len(target) {
				continue
			}

			matched := true
			for index := range baseSegments {
				if !equalPathSegment(baseSegments[index], target[index]) {
					matched = false
					break
				}
			}

			if !matched {
				continue
			}

			// 多个根目录嵌套时选择最长前缀，避免误用外层目录。
			if len(baseSegments) < bestSegments {
				continue
			}
			if len(baseSegments) == bestSegments && bestBase != "" && len(candidate.resolvedDir) <= len(bestBase) {
				continue
			}

			relSegments := target[len(baseSegments):]
			rel := "."
			if len(relSegments) > 0 {
				rel = filepath.Join(relSegments...)
			}

			bestBase = candidate.resolvedDir
			bestRel = rel
			bestSegments = len(baseSegments)
		}
	}

	if bestBase == "" {
		return "", "", fmt.Errorf("路径不在允许的文件根目录内")
	}

	return bestBase, bestRel, nil
}

func splitPathSegments(path string) []string {
	volume := filepath.VolumeName(path)
	rest := strings.TrimPrefix(path, volume)

	segments := strings.FieldsFunc(rest, func(r rune) bool {
		return r == '\\' || r == '/'
	})

	if volume != "" {
		return append([]string{volume}, segments...)
	}

	return segments
}

func equalPathSegment(left, right string) bool {
	if runtime.GOOS == "windows" {
		return strings.EqualFold(left, right)
	}

	return left == right
}

// isVirtualRoot 判断是否为平台虚拟根：Windows 的 "/" 映射为盘符列表，Unix 不是虚拟根。
func isVirtualRoot(path string) bool {
	return isVirtualRootPlatform(path)
}
