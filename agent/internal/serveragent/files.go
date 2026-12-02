package serveragent

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"io"
	"os"
	"path/filepath"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const maxListEntries = 1000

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

	dir, err := resolveRead(request.Path)
	if err != nil {
		result.Error = err.Error()
		s.enqueue(fileListMessage(result))
		return
	}

	entries, err := os.ReadDir(dir)
	if err != nil {
		result.Error = err.Error()
		s.enqueue(fileListMessage(result))
		return
	}

	if len(entries) > maxListEntries {
		entries = entries[:maxListEntries]
		result.Truncated = true
	}

	result.Path = dir
	for _, entry := range entries {
		info, err := entry.Info()
		if err != nil {
			continue
		}

		result.Entries = append(result.Entries, &agentv1.FileEntry{
			Name:           entry.Name(),
			Path:           filepath.Join(dir, entry.Name()),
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

	path, err := resolveRead(request.Path)
	if err != nil {
		bulk.writeError(transferID, bulkStreamDownload, agentErrorCode(err), err.Error())
		return
	}

	file, err := os.Open(path)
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

			// 首帧携带文件总长提示，供面板提前设置 Content-Length。
			if err := bulk.writeData(
				ctx,
				transferID,
				bulkStreamDownload,
				buffer[:read],
				uint64(info.Size()),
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
	case "mkdir":
		path, err := resolveWrite(request.Path)
		if err != nil {
			return err
		}
		return os.MkdirAll(path, 0o755)

	case "rename":
		source, err := resolveWrite(request.Path)
		if err != nil {
			return err
		}
		destination, err := resolveWrite(request.Destination)
		if err != nil {
			return err
		}
		if _, statErr := os.Stat(destination); statErr == nil {
			return &agentError{code: "file_exists", message: "目标路径已存在，未执行重命名"}
		}
		return os.Rename(source, destination)

	case "delete":
		path, err := resolveWrite(request.Path)
		if err != nil {
			return err
		}
		if request.Recursive {
			return os.RemoveAll(path)
		}
		return os.Remove(path)

	default:
		return fmt.Errorf("不支持的文件操作: %s", request.Operation)
	}
}
