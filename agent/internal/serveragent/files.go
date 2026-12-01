package serveragent

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"hash"
	"io"
	"os"
	"path/filepath"
	"strings"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

type uploadState struct {
	file   *os.File
	path   string
	hasher hash.Hash
	size   int64
}

// closeAllUploads 在会话断开时关闭并删除所有未完成的上传临时文件。
func (s *controlSession) closeAllUploads() {
	s.uploadsMu.Lock()
	defer s.uploadsMu.Unlock()

	for id, upload := range s.uploads {
		if upload == nil {
			continue
		}

		temp := upload.file.Name()
		_ = upload.file.Close()
		_ = os.Remove(temp)
		delete(s.uploads, id)
	}
}

func (s *controlSession) handleFileList(ctx context.Context, request *agentv1.FileListRequest) {
	result := &agentv1.FileListResult{RequestId: request.RequestId, Path: request.Path}

	dir, err := resolveRead(s.state.allowedRoots(), request.Path)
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

func (s *controlSession) handleFileDownload(request *agentv1.FileDownloadRequest) {
	path, err := resolveRead(s.state.allowedRoots(), request.Path)
	if err != nil {
		s.sendFileError(request.TransferId, err)
		return
	}

	file, err := os.Open(path)
	if err != nil {
		s.sendFileError(request.TransferId, err)
		return
	}
	defer file.Close()

	info, err := file.Stat()
	if err != nil || info.IsDir() {
		s.sendFileError(request.TransferId, fmt.Errorf("不是可下载的文件"))
		return
	}

	chunkSize := clamp(int(request.ChunkSize), 16*1024, 1024*1024)
	buffer := make([]byte, chunkSize)
	hasher := sha256.New()
	sequence := int32(0)
	var total int64

	for {
		read, readErr := file.Read(buffer)
		if read > 0 {
			hasher.Write(buffer[:read])
			total += int64(read)
			s.enqueue(&agentv1.AgentMessage{
				Payload: &agentv1.AgentMessage_FileChunk{FileChunk: &agentv1.FileChunk{
					TransferId: request.TransferId,
					Sequence:   sequence,
					Data:       append([]byte(nil), buffer[:read]...),
					TotalBytes: total,
				}},
			})
			sequence++
		}

		if readErr == io.EOF {
			break
		}
		if readErr != nil {
			s.sendFileError(request.TransferId, readErr)
			return
		}
	}

	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_FileChunk{FileChunk: &agentv1.FileChunk{
			TransferId: request.TransferId,
			Sequence:   sequence,
			Eof:        true,
			Sha256:     hex.EncodeToString(hasher.Sum(nil)),
			TotalBytes: total,
		}},
	})
}

func (s *controlSession) sendFileError(transferID string, err error) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_FileChunk{FileChunk: &agentv1.FileChunk{
			TransferId: transferID,
			Eof:        true,
			Error:      err.Error(),
		}},
	})
}

// handleFileUpload 串行执行，保持分块顺序；temp 文件与目标位于同一目录以便原子重命名。
func (s *controlSession) handleFileUpload(chunk *agentv1.FileUploadChunk) {
	s.uploadsMu.Lock()
	upload, exists := s.uploads[chunk.TransferId]
	s.uploadsMu.Unlock()

	if !exists {
		if s.state.isReadOnly() {
			s.finishUpload(chunk.TransferId, nil, "", fmt.Errorf("服务器处于只读模式，禁止文件写入"))
			return
		}

		path, err := resolveWrite(s.state.allowedRoots(), chunk.Path)
		if err != nil {
			s.finishUpload(chunk.TransferId, nil, "", err)
			return
		}

		file, err := os.CreateTemp(filepath.Dir(path), ".cardo-upload-*")
		if err != nil {
			s.finishUpload(chunk.TransferId, nil, path, err)
			return
		}

		upload = &uploadState{file: file, path: path, hasher: sha256.New()}
		s.uploadsMu.Lock()
		s.uploads[chunk.TransferId] = upload
		s.uploadsMu.Unlock()
	}

	if len(chunk.Data) > 0 {
		if _, err := upload.file.Write(chunk.Data); err != nil {
			s.finishUpload(chunk.TransferId, upload, upload.path, err)
			return
		}
		upload.hasher.Write(chunk.Data)
		upload.size += int64(len(chunk.Data))
	}

	if !chunk.Eof {
		return
	}

	actual := hex.EncodeToString(upload.hasher.Sum(nil))
	if chunk.ExpectedSha256 != "" && !strings.EqualFold(chunk.ExpectedSha256, actual) {
		s.finishUpload(chunk.TransferId, upload, upload.path,
			fmt.Errorf("上传内容 SHA-256 校验失败"))
		return
	}

	s.finishUpload(chunk.TransferId, upload, upload.path, nil)
}

func (s *controlSession) finishUpload(transferID string, upload *uploadState, path string, failure error) {
	s.uploadsMu.Lock()
	if upload != nil {
		delete(s.uploads, transferID)
	}
	s.uploadsMu.Unlock()

	tempName := ""
	result := &agentv1.FileOpResult{RequestId: transferID}

	if upload != nil {
		tempName = upload.file.Name()
		upload.file.Close()
	}

	if failure == nil {
		if err := os.Rename(tempName, path); err != nil {
			failure = err
		}
	}

	if failure != nil {
		if tempName != "" {
			os.Remove(tempName)
		}
		result.Error = failure.Error()
	} else {
		result.Success = true
	}

	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_FileOp{FileOp: result},
	})
}

func (s *controlSession) handleFileOp(request *agentv1.FileOpRequest) {
	result := &agentv1.FileOpResult{RequestId: request.RequestId}
	err := s.applyFileOp(request)

	if err != nil {
		result.Error = err.Error()
	} else {
		result.Success = true
	}

	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_FileOp{FileOp: result},
	})
}

func (s *controlSession) applyFileOp(request *agentv1.FileOpRequest) error {
	if s.state.isReadOnly() {
		return fmt.Errorf("服务器处于只读模式，禁止文件操作")
	}

	roots := s.state.allowedRoots()

	switch request.Operation {
	case "mkdir":
		path, err := resolveWrite(roots, request.Path)
		if err != nil {
			return err
		}
		return os.MkdirAll(path, 0o755)

	case "rename":
		source, err := resolveWrite(roots, request.Path)
		if err != nil {
			return err
		}
		destination, err := resolveWrite(roots, request.Destination)
		if err != nil {
			return err
		}
		return os.Rename(source, destination)

	case "delete":
		path, err := resolveWrite(roots, request.Path)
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
