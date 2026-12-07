package appdeploy

import (
	"archive/tar"
	"archive/zip"
	"compress/gzip"
	"context"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"io"
	"net/url"
	"os"
	"path/filepath"
	"strings"
)

const (
	maxArtifactBytes  = int64(1) << 30 // 1GiB
	maxExtractedFiles = 20000
)

// ArtifactSource 拉取控制面或外部 URL 上的制品；由 Node Agent 注入。
type ArtifactSource interface {
	OpenArtifact(ctx context.Context, rawURL string) (io.ReadCloser, int64, error)
}

// downloadArtifact 流式落盘并校验 SHA-256；返回最终制品路径。
func downloadArtifact(
	ctx context.Context,
	source ArtifactSource,
	rawURL, wantSha, dir string,
) (string, error) {
	if source == nil {
		return "", fmt.Errorf("artifact_source_unavailable: 未配置制品下载客户端")
	}

	if strings.TrimSpace(rawURL) == "" {
		return "", fmt.Errorf("artifact_invalid: 缺少制品地址")
	}

	if len(wantSha) != 64 {
		return "", fmt.Errorf("artifact_invalid: 制品缺少合法 sha256")
	}

	body, length, err := source.OpenArtifact(ctx, rawURL)
	if err != nil {
		return "", fmt.Errorf("artifact_download_failed: %w", err)
	}
	defer body.Close()

	if length > maxArtifactBytes {
		return "", fmt.Errorf("artifact_too_large: 制品超过 1GiB")
	}

	if err := os.MkdirAll(dir, 0o755); err != nil {
		return "", fmt.Errorf("创建制品目录失败: %w", err)
	}

	temp, err := os.CreateTemp(dir, "download-*")
	if err != nil {
		return "", fmt.Errorf("创建临时文件失败: %w", err)
	}

	tempPath := temp.Name()
	cleanup := func() {
		_ = temp.Close()
		_ = os.Remove(tempPath)
	}

	hasher := sha256.New()
	written, err := io.Copy(io.MultiWriter(temp, hasher), io.LimitReader(body, maxArtifactBytes+1))
	if err != nil {
		cleanup()
		return "", fmt.Errorf("下载制品失败: %w", err)
	}

	if written > maxArtifactBytes {
		cleanup()
		return "", fmt.Errorf("artifact_too_large: 制品超过 1GiB")
	}

	if err := temp.Close(); err != nil {
		cleanup()
		return "", fmt.Errorf("写入制品失败: %w", err)
	}

	actual := hex.EncodeToString(hasher.Sum(nil))
	if !strings.EqualFold(actual, wantSha) {
		_ = os.Remove(tempPath)
		return "", fmt.Errorf("artifact_checksum_mismatch: 期望 %s，实际 %s", wantSha, actual)
	}

	final := filepath.Join(dir, artifactFileName(rawURL))
	_ = os.Remove(final)
	if err := os.Rename(tempPath, final); err != nil {
		_ = os.Remove(tempPath)
		return "", fmt.Errorf("保存制品失败: %w", err)
	}

	return final, nil
}

// unpackArtifact 按文件头识别 tar.gz / zip 并解压，单文件制品只设置可执行权限；
// 返回默认可执行文件。控制面制品地址以随机 ID 结尾，不能依赖扩展名。
func unpackArtifact(artifactPath string) (string, error) {
	switch archiveKind(artifactPath) {
	case "tar.gz":
		return unpackTarGz(artifactPath)
	case "zip":
		return unpackZip(artifactPath)
	default:
		if err := os.Chmod(artifactPath, 0o755); err != nil {
			return "", fmt.Errorf("设置制品权限失败: %w", err)
		}
		return artifactPath, nil
	}
}

// archiveKind 读取文件头识别压缩格式；未知格式按单文件处理。
func archiveKind(path string) string {
	file, err := os.Open(path)
	if err != nil {
		return ""
	}
	defer file.Close()

	header := make([]byte, 4)
	read, err := io.ReadFull(file, header)
	if err != nil || read < 4 {
		return ""
	}

	switch {
	case header[0] == 0x1f && header[1] == 0x8b:
		return "tar.gz"
	case header[0] == 'P' && header[1] == 'K':
		return "zip"
	default:
		return ""
	}
}

func unpackTarGz(artifactPath string) (string, error) {
	file, err := os.Open(artifactPath)
	if err != nil {
		return "", fmt.Errorf("打开制品失败: %w", err)
	}
	defer file.Close()

	gzipReader, err := gzip.NewReader(file)
	if err != nil {
		return "", fmt.Errorf("解压制品失败: %w", err)
	}
	defer gzipReader.Close()

	base := filepath.Dir(artifactPath)
	reader := tar.NewReader(gzipReader)
	var fallback string
	var files int
	var total int64

	for {
		header, err := reader.Next()
		if err == io.EOF {
			break
		}
		if err != nil {
			return "", fmt.Errorf("读取 tar 失败: %w", err)
		}

		files++
		if files > maxExtractedFiles {
			return "", fmt.Errorf("artifact_too_large: 解压文件数量超限")
		}

		target, err := safeJoin(base, header.Name)
		if err != nil {
			return "", err
		}

		switch header.Typeflag {
		case tar.TypeDir:
			if err := os.MkdirAll(target, 0o755); err != nil {
				return "", fmt.Errorf("创建目录失败: %w", err)
			}
		case tar.TypeReg, tar.TypeRegA:
			if err := os.MkdirAll(filepath.Dir(target), 0o755); err != nil {
				return "", fmt.Errorf("创建目录失败: %w", err)
			}

			total += header.Size
			if total > maxArtifactBytes {
				return "", fmt.Errorf("artifact_too_large: 解压后超过 1GiB")
			}

			created, err := os.OpenFile(target, os.O_CREATE|os.O_WRONLY|os.O_TRUNC, 0o755)
			if err != nil {
				return "", fmt.Errorf("写入文件失败: %w", err)
			}

			_, copyErr := io.Copy(created, io.LimitReader(reader, header.Size))
			closeErr := created.Close()
			if copyErr != nil {
				return "", fmt.Errorf("解压文件失败: %w", copyErr)
			}
			if closeErr != nil {
				return "", fmt.Errorf("写入文件失败: %w", closeErr)
			}
			_ = os.Chmod(target, 0o755)
			if fallback == "" && !isMetadataFile(header.Name) {
				fallback = target
			}
		case tar.TypeSymlink, tar.TypeLink:
			return "", fmt.Errorf("artifact_invalid: 制品包含不允许的链接")
		}
	}

	if fallback == "" {
		return "", fmt.Errorf("artifact_invalid: 压缩包中没有可执行文件")
	}
	return fallback, nil
}

func unpackZip(artifactPath string) (string, error) {
	reader, err := zip.OpenReader(artifactPath)
	if err != nil {
		return "", fmt.Errorf("打开 zip 失败: %w", err)
	}
	defer reader.Close()

	base := filepath.Dir(artifactPath)
	var fallback string
	var files int
	var total int64

	for _, entry := range reader.File {
		files++
		if files > maxExtractedFiles {
			return "", fmt.Errorf("artifact_too_large: 解压文件数量超限")
		}

		target, err := safeJoin(base, entry.Name)
		if err != nil {
			return "", err
		}

		if entry.FileInfo().Mode()&os.ModeSymlink != 0 {
			return "", fmt.Errorf("artifact_invalid: 制品包含不允许的链接")
		}

		if entry.FileInfo().IsDir() {
			if err := os.MkdirAll(target, 0o755); err != nil {
				return "", fmt.Errorf("创建目录失败: %w", err)
			}
			continue
		}

		total += int64(entry.UncompressedSize64)
		if total > maxArtifactBytes {
			return "", fmt.Errorf("artifact_too_large: 解压后超过 1GiB")
		}

		if err := os.MkdirAll(filepath.Dir(target), 0o755); err != nil {
			return "", fmt.Errorf("创建目录失败: %w", err)
		}

		source, err := entry.Open()
		if err != nil {
			return "", fmt.Errorf("读取 zip 条目失败: %w", err)
		}

		created, err := os.OpenFile(target, os.O_CREATE|os.O_WRONLY|os.O_TRUNC, 0o755)
		if err != nil {
			source.Close()
			return "", fmt.Errorf("写入文件失败: %w", err)
		}

		_, copyErr := io.Copy(created, source)
		source.Close()
		closeErr := created.Close()
		if copyErr != nil {
			return "", fmt.Errorf("解压文件失败: %w", copyErr)
		}
		if closeErr != nil {
			return "", fmt.Errorf("写入文件失败: %w", closeErr)
		}

		_ = os.Chmod(target, 0o755)
		if fallback == "" && !isMetadataFile(entry.Name) {
			fallback = target
		}
	}

	if fallback == "" {
		return "", fmt.Errorf("artifact_invalid: 压缩包中没有可执行文件")
	}
	return fallback, nil
}

// safeJoin 拼接解压路径并拒绝路径穿越与绝对路径。
func safeJoin(base, name string) (string, error) {
	cleaned := filepath.Clean(filepath.FromSlash(name))
	if cleaned == "." {
		return base, nil
	}

	if filepath.IsAbs(cleaned) || filepath.VolumeName(cleaned) != "" {
		return "", fmt.Errorf("artifact_invalid: 非法的压缩包路径 %q", name)
	}

	target := filepath.Join(base, cleaned)
	relative, err := filepath.Rel(base, target)
	if err != nil || relative == ".." || strings.HasPrefix(relative, ".."+string(filepath.Separator)) {
		return "", fmt.Errorf("artifact_invalid: 压缩包路径越界 %q", name)
	}

	return target, nil
}

func artifactFileName(rawURL string) string {
	parsed, err := url.Parse(rawURL)
	if err == nil && parsed.Path != "" {
		name := filepath.Base(parsed.Path)
		if name != "." && name != "/" && name != "" {
			return sanitizeName(name)
		}
	}
	return "artifact.bin"
}

func sanitizeName(name string) string {
	var builder strings.Builder
	for _, char := range name {
		switch {
		case char >= 'a' && char <= 'z', char >= 'A' && char <= 'Z', char >= '0' && char <= '9':
			builder.WriteRune(char)
		case char == '.', char == '-', char == '_':
			builder.WriteRune(char)
		}
	}
	value := strings.Trim(builder.String(), ".")
	if value == "" {
		return "artifact.bin"
	}
	return value
}

func isMetadataFile(name string) bool {
	base := strings.ToLower(filepath.Base(name))
	return strings.HasPrefix(base, "readme") ||
		strings.HasPrefix(base, "license") ||
		strings.HasSuffix(base, ".md") ||
		strings.HasSuffix(base, ".txt")
}
