package appdeploy

import (
	"context"
	"fmt"
	"os"
	"path/filepath"
	"runtime"
	"strings"
)

// 制品选择、SHA-256 缓存与 current 软链切换。

// ensureArtifact 按 sha 缓存制品；目录已带完成标记时直接复用。
func (e *Executor) ensureArtifact(ctx context.Context, url, sha, dir string) error {
	if strings.TrimSpace(url) == "" {
		return nil
	}

	marker := filepath.Join(dir, artifactMark)
	if data, err := os.ReadFile(marker); err == nil && strings.TrimSpace(string(data)) == sha {
		return nil
	}

	if err := os.RemoveAll(dir); err != nil {
		return fmt.Errorf("重置制品缓存失败: %w", err)
	}

	artifact, err := downloadArtifact(ctx, e.source, url, sha, dir)
	if err != nil {
		return err
	}

	if _, err := unpackArtifact(artifact); err != nil {
		return err
	}

	return os.WriteFile(marker, []byte(sha+"\n"), 0o600)
}

// selectArtifact 严格按本机架构选择多架构制品；未命中直接报错，避免静默跳过制品。
func selectArtifact(process Process) (string, string, error) {
	if len(process.Artifacts) == 0 {
		return process.ArtifactURL, process.Sha256, nil
	}

	for _, artifact := range process.Artifacts {
		if artifact.Arch == runtime.GOARCH {
			if strings.TrimSpace(artifact.URL) == "" || strings.TrimSpace(artifact.Sha256) == "" {
				return "", "", fmt.Errorf("artifact_invalid: 架构 %s 的制品地址或校验和为空", runtime.GOARCH)
			}
			return artifact.URL, artifact.Sha256, nil
		}
	}

	return "", "", fmt.Errorf("artifact_unsupported_arch: 应用包未提供 %s 架构制品", runtime.GOARCH)
}

func cacheKey(process Process, sha string) string {
	key := strings.ToLower(strings.TrimSpace(sha))
	if len(key) < 12 {
		key = strings.ReplaceAll(process.Name, "-", "")
	}
	if len(key) > 16 {
		key = key[:16]
	}
	if key == "" {
		key = "latest"
	}
	return key
}

// resolveRelativeExecutable 返回相对制品目录的可执行文件路径；绝对命令保持不变。
func resolveRelativeExecutable(process Process, artifactDir string) (string, error) {
	command := strings.TrimSpace(process.Command)

	if command == "" {
		exe, err := findExecutable(artifactDir)
		if err != nil {
			return "", err
		}
		relative, err := filepath.Rel(artifactDir, exe)
		if err != nil {
			return "", fmt.Errorf("解析可执行文件路径失败: %w", err)
		}
		return relative, nil
	}

	if filepath.IsAbs(command) {
		return command, nil
	}

	candidate := filepath.Join(artifactDir, command)
	if !strings.ContainsAny(command, `/\`) {
		if _, err := os.Stat(candidate); err != nil {
			if exe, findErr := findExecutable(artifactDir); findErr == nil {
				relative, relErr := filepath.Rel(artifactDir, exe)
				if relErr == nil {
					return relative, nil
				}
			}
		}
	}

	info, err := os.Stat(candidate)
	if err != nil || info.IsDir() {
		return "", fmt.Errorf("启动命令不可执行: %s", command)
	}

	relative, err := filepath.Rel(artifactDir, candidate)
	if err != nil {
		return "", fmt.Errorf("解析可执行文件路径失败: %w", err)
	}
	return relative, nil
}

// findExecutable 在制品目录中寻找默认可执行文件（解压后的首个非元数据文件）。
func findExecutable(dir string) (string, error) {
	entries, err := os.ReadDir(dir)
	if err != nil {
		return "", fmt.Errorf("读取制品目录失败: %w", err)
	}

	var candidate string
	for _, entry := range entries {
		if entry.IsDir() || isMetadataFile(entry.Name()) || strings.HasPrefix(entry.Name(), ".") {
			continue
		}

		info, err := entry.Info()
		if err != nil {
			continue
		}

		if info.Mode()&0o111 != 0 {
			return filepath.Join(dir, entry.Name()), nil
		}

		if candidate == "" {
			candidate = filepath.Join(dir, entry.Name())
		}
	}

	if candidate == "" {
		return "", fmt.Errorf("artifact_invalid: 制品目录中没有可执行文件")
	}
	return candidate, nil
}

// switchCurrent 原子切换 current 软链：先建临时链接再 rename。
func switchCurrent(link, target string) error {
	_ = os.Remove(link + ".tmp")

	relative, err := filepath.Rel(filepath.Dir(link), target)
	if err != nil {
		relative = target
	}

	if err := os.Symlink(relative, link+".tmp"); err != nil {
		return fmt.Errorf("创建制品软链失败: %w", err)
	}

	if err := os.Rename(link+".tmp", link); err != nil {
		_ = os.Remove(link + ".tmp")
		return fmt.Errorf("切换制品软链失败: %w", err)
	}

	return nil
}
