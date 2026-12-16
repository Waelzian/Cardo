package serveragent

import (
	"bytes"
	"context"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"unicode/utf8"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const (
	maxListEntries = 1000
	maxReadBytes   = 2 * 1024 * 1024
)

func (s *controlSession) handleFileList(ctx context.Context, request *agentv1.FileListRequest) {
	result := &agentv1.FileListResult{RequestId: request.RequestId, Path: request.Path}

	if !s.state.filesAllowed() {
		result.Error = "服务器未开启文件管理能力"
		s.enqueue(fileListMessage(result))
		return
	}

	if isVirtualRoot(request.Path) {
		result.Path = "/"
		result.Entries = virtualRootEntries()
		s.enqueue(fileListMessage(result))
		return
	}

	dir, err := openRootedRead(request.Path)
	if err != nil {
		result.Error = err.Error()
		s.enqueue(fileListMessage(result))
		return
	}
	defer dir.Close()

	directory, err := dir.root.Open(dir.rel)
	if err != nil {
		result.Error = err.Error()
		s.enqueue(fileListMessage(result))
		return
	}
	defer directory.Close()

	entries, err := directory.ReadDir(maxListEntries + 1)
	if err != nil {
		result.Error = err.Error()
		s.enqueue(fileListMessage(result))
		return
	}

	if len(entries) > maxListEntries {
		entries = entries[:maxListEntries]
		result.Truncated = true
	}

	result.Path = dir.path
	for _, entry := range entries {
		info, err := entry.Info()
		if err != nil {
			continue
		}

		result.Entries = append(result.Entries, &agentv1.FileEntry{
			Name:           entry.Name(),
			Path:           filepath.Join(dir.path, entry.Name()),
			IsDirectory:    entry.IsDir(),
			Size:           info.Size(),
			ModifiedAtUnix: info.ModTime().Unix(),
			Mode:           info.Mode().String(),
		})
	}

	s.enqueue(fileListMessage(result))
}

func fileListMessage(result *agentv1.FileListResult) *agentv1.AgentMessage {
	return &agentv1.AgentMessage{Payload: &agentv1.AgentMessage_FileList{FileList: result}}
}

// handleFileRead 读取 UTF-8 文本用于在线编辑；超过 2MB 只返回大小并标记截断。
func (s *controlSession) handleFileRead(ctx context.Context, request *agentv1.FileReadRequest) {
	result := &agentv1.FileReadResult{RequestId: request.RequestId, Path: request.Path}

	if !s.state.filesAllowed() {
		result.Error = "服务器未开启文件管理能力"
		result.ErrorCode = "files_disabled"
		s.enqueue(fileReadMessage(result))
		return
	}

	handle, err := openRootedRead(request.Path)
	if err != nil {
		result.Error = err.Error()
		result.ErrorCode = agentErrorCode(err)
		s.enqueue(fileReadMessage(result))
		return
	}
	defer handle.Close()

	info, err := handle.root.Stat(handle.rel)
	if err != nil {
		result.Error = err.Error()
		if os.IsNotExist(err) {
			result.ErrorCode = "not_found"
		} else {
			result.ErrorCode = "invalid_request"
		}
		s.enqueue(fileReadMessage(result))
		return
	}

	if info.IsDir() || !info.Mode().IsRegular() {
		result.Error = "只能读取普通文件"
		result.ErrorCode = "invalid_request"
		s.enqueue(fileReadMessage(result))
		return
	}

	maxBytes := int(request.MaxBytes)
	if maxBytes <= 0 || maxBytes > maxReadBytes {
		maxBytes = maxReadBytes
	}

	result.Path = handle.path
	result.Size = info.Size()

	if info.Size() > int64(maxBytes) {
		result.Truncated = true
		s.enqueue(fileReadMessage(result))
		return
	}

	select {
	case <-ctx.Done():
		result.Error = ctx.Err().Error()
		result.ErrorCode = agentErrorCode(ctx.Err())
		s.enqueue(fileReadMessage(result))
		return
	default:
	}

	data, err := handle.root.ReadFile(handle.rel)
	if err != nil {
		result.Error = err.Error()
		result.ErrorCode = "internal"
		s.enqueue(fileReadMessage(result))
		return
	}

	sum := sha256.Sum256(data)
	result.Data = data
	result.Sha256 = hex.EncodeToString(sum[:])
	result.Size = int64(len(data))
	result.Crlf = bytes.Contains(data, []byte{0x0D, 0x0A})

	head := data
	if len(head) > 8192 {
		head = head[:8192]
	}

	result.Binary = bytes.IndexByte(head, 0) >= 0
	switch {
	case !utf8.Valid(data):
		result.Encoding = "non-utf8"
		result.Binary = true
	case bytes.HasPrefix(data, []byte{0xEF, 0xBB, 0xBF}):
		result.Encoding = "utf-8-bom"
		result.HasBom = true
	default:
		result.Encoding = "utf-8"
	}

	s.enqueue(fileReadMessage(result))
}

func fileReadMessage(result *agentv1.FileReadResult) *agentv1.AgentMessage {
	return &agentv1.AgentMessage{Payload: &agentv1.AgentMessage_FileRead{FileRead: result}}
}

func (s *controlSession) handleFileDownload(ctx context.Context, request *agentv1.FileDownloadRequest) {
	bulk := s.currentBulk()
	if bulk == nil {
		return
	}

	transferID := request.TransferId

	if !s.state.filesAllowed() {
		bulk.writeError(transferID, bulkStreamDownload, "files_disabled", "服务器未开启文件管理能力")
		return
	}

	handle, err := openRootedRead(request.Path)
	if err != nil {
		bulk.writeError(transferID, bulkStreamDownload, agentErrorCode(err), err.Error())
		return
	}
	defer handle.Close()

	file, err := handle.root.Open(handle.rel)
	if err != nil {
		bulk.writeError(transferID, bulkStreamDownload, "invalid_request", err.Error())
		return
	}
	defer file.Close()

	info, err := file.Stat()
	if err != nil || info.IsDir() {
		bulk.writeError(transferID, bulkStreamDownload, "invalid_request", "不是可下载的文件")
		return
	}

	chunkSize := clamp(int(request.ChunkSize), 16*1024, bulkMaxPayload)
	buffer := make([]byte, chunkSize)
	hasher := sha256.New()
	var total int64
	// 打开时的大小作为首帧长度提示，面板据此设置 Content-Length；
	// 若传输中文件变化，最终 END 的长度校验会失败并中断响应。
	sizeHint := uint64(info.Size())

	for {
		select {
		case <-ctx.Done():
			bulk.writeError(transferID, bulkStreamDownload, agentErrorCode(ctx.Err()), ctx.Err().Error())
			return
		default:
		}

		read, readErr := file.Read(buffer)
		if read > 0 {
			hasher.Write(buffer[:read])
			total += int64(read)

			if err := bulk.writeData(
				ctx,
				transferID,
				bulkStreamDownload,
				buffer[:read],
				sizeHint,
			); err != nil {
				bulk.writeError(transferID, bulkStreamDownload, agentErrorCode(err), err.Error())
				return
			}
		}

		if readErr == io.EOF {
			break
		}
		if readErr != nil {
			bulk.writeError(transferID, bulkStreamDownload, "internal", readErr.Error())
			return
		}
	}

	_ = bulk.writeEnd(
		transferID,
		bulkStreamDownload,
		hex.EncodeToString(hasher.Sum(nil)),
		uint64(total))
}

func (s *controlSession) handleFileOp(ctx context.Context, request *agentv1.FileOpRequest) {
	result := &agentv1.FileOpResult{RequestId: request.RequestId}
	err := s.applyFileOp(ctx, request)

	if err != nil {
		result.Error = err.Error()
		result.ErrorCode = agentErrorCode(err)
	} else {
		result.Success = true
	}

	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_FileOp{FileOp: result},
	})
}

func (s *controlSession) applyFileOp(ctx context.Context, request *agentv1.FileOpRequest) error {
	select {
	case <-ctx.Done():
		return ctx.Err()
	default:
	}

	if !s.state.filesAllowed() {
		return &agentError{code: "files_disabled", message: "服务器未开启文件管理能力"}
	}

	if s.state.isReadOnly() {
		return &agentError{code: "read_only", message: "服务器处于只读模式，禁止文件操作"}
	}

	switch request.Operation {
	case "chmod", "batch_delete", "batch_move", "compress", "extract":
		return s.applyExtendedFileOp(ctx, request)

	case "mkdir":
		handle, err := openRootedWrite(request.Path)
		if err != nil {
			return err
		}
		defer handle.Close()
		return handle.root.MkdirAll(handle.rel, 0o755)

	case "rename":
		source, err := openRootedWrite(request.Path)
		if err != nil {
			return err
		}
		defer source.Close()

		destination, err := openRootedWrite(request.Destination)
		if err != nil {
			return err
		}
		defer destination.Close()

		// 一个 os.Root 只能操作自己的目录树，跨根目录移动需要两次独立操作，不做。
		if !sameRootBase(source.base, destination.base) {
			return &agentError{code: "invalid_request", message: "不支持跨文件根目录重命名"}
		}

		if _, statErr := source.root.Stat(destination.rel); statErr == nil {
			return &agentError{code: "file_exists", message: "目标路径已存在，未执行重命名"}
		}
		return source.root.Rename(source.rel, destination.rel)

	case "delete":
		handle, err := openRootedWrite(request.Path)
		if err != nil {
			return err
		}
		defer handle.Close()

		if request.Recursive {
			return handle.root.RemoveAll(handle.rel)
		}
		return handle.root.Remove(handle.rel)

	default:
		return fmt.Errorf("不支持的文件操作: %s", request.Operation)
	}
}

func sameRootBase(left, right string) bool {
	if runtime.GOOS == "windows" {
		return strings.EqualFold(left, right)
	}

	return left == right
}
