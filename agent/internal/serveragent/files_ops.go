package serveragent

import (
	"context"
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"unicode/utf8"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

// applyExtendedFileOp 承载 Batch 2 的批量、权限与压缩操作；路径仍全部经过 os.Root 校验。
func (s *controlSession) applyExtendedFileOp(ctx context.Context, request *agentv1.FileOpRequest) error {
	switch request.Operation {
	case "chmod":
		return applyChmod(ctx, request)
	case "batch_delete":
		return applyBatchDelete(ctx, request)
	case "batch_move":
		return applyBatchMove(ctx, request)
	case "compress":
		return applyCompress(ctx, request)
	case "extract":
		return applyExtract(ctx, request)
	default:
		return fmt.Errorf("不支持的文件操作: %s", request.Operation)
	}
}

func applyChmod(ctx context.Context, request *agentv1.FileOpRequest) error {
	if runtime.GOOS == "windows" {
		return &agentError{code: "not_supported", message: "Windows 暂不支持修改文件权限"}
	}

	if err := ctx.Err(); err != nil {
		return err
	}

	mode := os.FileMode(request.Mode & 0o777)
	handle, err := openRootedWrite(request.Path)
	if err != nil {
		return err
	}
	defer handle.Close()

	unlock := lockPaths(handle.path)
	defer unlock()

	if !request.Recursive {
		if err := ctx.Err(); err != nil {
			return err
		}
		return handle.root.Chmod(handle.rel, mode)
	}

	return walkRoot(ctx, handle.root, handle.rel, func(rel string, info os.FileInfo) error {
		if err := ctx.Err(); err != nil {
			return err
		}

		// 符号链接的权限属于链接本身，修改会作用到目标，直接跳过。
		if info.Mode()&os.ModeSymlink != 0 {
			return nil
		}

		return handle.root.Chmod(rel, mode)
	})
}

func applyBatchDelete(ctx context.Context, request *agentv1.FileOpRequest) error {
	paths := normalizeBatchPaths(request)
	if len(paths) == 0 {
		return &agentError{code: "invalid_request", message: "没有要删除的路径"}
	}

	var failures []string
	completed := 0

	for _, item := range paths {
		if err := ctx.Err(); err != nil {
			return err
		}

		handle, err := openRootedWrite(item)
		if err != nil {
			failures = append(failures, fmt.Sprintf("%s: %v", item, err))
			continue
		}

		unlock := lockPaths(handle.path)
		if request.Recursive {
			err = handle.root.RemoveAll(handle.rel)
		} else {
			err = handle.root.Remove(handle.rel)
		}
		unlock()
		handle.Close()

		if err != nil {
			failures = append(failures, fmt.Sprintf("%s: %v", item, err))
			continue
		}

		completed++
	}

	if len(failures) > 0 {
		return batchError(completed, len(paths), failures)
	}

	return nil
}

func applyBatchMove(ctx context.Context, request *agentv1.FileOpRequest) error {
	paths := normalizeBatchPaths(request)
	if len(paths) == 0 {
		return &agentError{code: "invalid_request", message: "没有要移动的路径"}
	}

	destination, err := openRootedWrite(request.Destination)
	if err != nil {
		return err
	}
	defer destination.Close()

	info, err := destination.root.Stat(destination.rel)
	if err != nil || !info.IsDir() {
		return &agentError{code: "invalid_request", message: "目标必须是已存在的目录"}
	}

	var failures []string
	completed := 0

	for _, item := range paths {
		if err := ctx.Err(); err != nil {
			return err
		}

		source, err := openRootedWrite(item)
		if err != nil {
			failures = append(failures, fmt.Sprintf("%s: %v", item, err))
			continue
		}

		if !sameRootBase(source.base, destination.base) {
			source.Close()
			failures = append(failures, item+": 不支持跨文件根目录移动")
			continue
		}

		baseName := filepath.Base(source.rel)
		targetRel := filepath.Join(destination.rel, baseName)
		if targetRel == destination.rel || targetRel == source.rel {
			source.Close()
			failures = append(failures, item+": 目标与源路径相同")
			continue
		}

		targetPath := filepath.Join(destination.path, baseName)
		unlock := lockPaths(source.path, targetPath)

		var moveErr error
		if _, statErr := source.root.Lstat(targetRel); statErr == nil {
			moveErr = &agentError{code: "file_exists", message: "目标位置已存在同名文件"}
		} else if !errors.Is(statErr, fs.ErrNotExist) {
			moveErr = statErr
		} else {
			moveErr = source.root.Rename(source.rel, targetRel)
		}

		unlock()
		source.Close()

		if moveErr != nil {
			failures = append(failures, fmt.Sprintf("%s: %v", item, moveErr))
			continue
		}

		completed++
	}

	if len(failures) > 0 {
		return batchError(completed, len(paths), failures)
	}

	return nil
}

func applyCompress(ctx context.Context, request *agentv1.FileOpRequest) error {
	if err := ctx.Err(); err != nil {
		return err
	}

	paths := normalizeBatchPaths(request)
	if len(paths) == 0 {
		return &agentError{code: "invalid_request", message: "没有要压缩的路径"}
	}

	destination, err := openRootedWrite(request.Destination)
	if err != nil {
		return err
	}
	defer destination.Close()

	format := archiveFormatByName(destination.rel, request.Format)
	sources := make([]rootedSource, 0, len(paths))
	handles := make([]*rootHandle, 0, len(paths))

	defer func() {
		for _, handle := range handles {
			handle.Close()
		}
	}()

	destinationSlash := filepath.ToSlash(destination.rel)

	for _, item := range paths {
		if err := ctx.Err(); err != nil {
			return err
		}

		handle, err := openRootedRead(item)
		if err != nil {
			return err
		}
		handles = append(handles, handle)

		if !sameRootBase(handle.base, destination.base) {
			return &agentError{code: "invalid_request", message: "压缩目标必须与源文件位于同一文件根目录"}
		}

		sourceSlash := filepath.ToSlash(handle.rel)
		if sameArchivePath(sourceSlash, destinationSlash) {
			return &agentError{code: "invalid_request", message: "压缩目标不能与源文件相同"}
		}

		// 压缩包写在源目录内部会在遍历时把自身也读进去，直接拒绝（统一按 / 比较，兼容 Windows）。
		if sourceSlash == "." || isArchivePathInside(destinationSlash, sourceSlash) {
			return &agentError{code: "invalid_request", message: "压缩目标不能位于源目录内部"}
		}

		sources = append(sources, rootedSource{
			rel:  handle.rel,
			name: filepath.Base(handle.rel),
		})
	}

	return writeArchive(ctx, destination.root, sources, destination.rel, format, destination.path)
}

func applyExtract(ctx context.Context, request *agentv1.FileOpRequest) error {
	if err := ctx.Err(); err != nil {
		return err
	}

	archive, err := openRootedRead(request.Path)
	if err != nil {
		return err
	}
	defer archive.Close()

	format := strings.ToLower(strings.TrimSpace(request.Format))
	if format == "" {
		format = detectArchiveFormat(filepath.Base(archive.rel))
	}

	if format == "" {
		return &agentError{code: "invalid_request", message: "无法识别压缩格式，仅支持 .tar.gz 与 .zip"}
	}

	destinationPath := request.Destination
	if destinationPath == "" {
		destinationPath = archive.path + ".extracted"
	}

	destination, err := openRootedWrite(destinationPath)
	if err != nil {
		return err
	}
	defer destination.Close()

	if !sameRootBase(archive.base, destination.base) {
		return &agentError{code: "invalid_request", message: "解压目标必须与压缩包位于同一文件根目录"}
	}

	unlock := lockPaths(destination.path)
	defer unlock()

	if err := destination.root.MkdirAll(destination.rel, 0o755); err != nil {
		return fmt.Errorf("创建解压目录失败: %w", err)
	}

	return extractArchive(ctx, destination.root, archive.rel, destination.rel, format)
}

func normalizeBatchPaths(request *agentv1.FileOpRequest) []string {
	paths := make([]string, 0, len(request.Paths)+1)

	for _, item := range request.Paths {
		if item != "" {
			paths = append(paths, item)
		}
	}

	if len(paths) == 0 && request.Path != "" {
		paths = append(paths, request.Path)
	}

	return paths
}

func sameArchivePath(left, right string) bool {
	if runtime.GOOS == "windows" {
		return strings.EqualFold(left, right)
	}
	return left == right
}

func isArchivePathInside(destination, source string) bool {
	if !strings.HasSuffix(source, "/") {
		source += "/"
	}
	if runtime.GOOS == "windows" {
		return strings.HasPrefix(strings.ToLower(destination), strings.ToLower(source))
	}
	return strings.HasPrefix(destination, source)
}

func truncateUTF8(value string, maxBytes int) string {
	if maxBytes <= 0 {
		return ""
	}
	if len(value) <= maxBytes {
		return value
	}

	cut := maxBytes
	for cut > 0 && !utf8.RuneStart(value[cut]) {
		cut--
	}

	return strings.ToValidUTF8(value[:cut], "")
}

func batchError(completed, total int, failures []string) error {
	message := fmt.Sprintf("%d/%d 项完成；失败：%s", completed, total, strings.Join(failures, "；"))
	return &agentError{code: "batch_partial", message: truncateUTF8(message, 2000)}
}
