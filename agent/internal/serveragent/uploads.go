package serveragent

import (
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"hash"
	"os"
	"path/filepath"
	"strings"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const uploadQueueDepth = 32

type uploadState struct {
	file      *os.File
	path      string
	hasher    hash.Hash
	size      int64
	overwrite bool
	queue     chan *agentv1.FileUploadChunk
	release   func()
}

// handleFileUpload 只负责校验、建状态与入队；真正的落盘在每传输一个写协程中完成，
// 因此单个慢磁盘不会阻塞控制流的接收循环。队列满时阻塞接收循环，形成对面板的背压。
func (s *controlSession) handleFileUpload(chunk *agentv1.FileUploadChunk) {
	// 已拒绝的传输不再逐块回错；面板收到首个拒绝后会立即停止发送。
	if s.isRejected(chunk.TransferId) {
		if chunk.Eof {
			s.clearRejected(chunk.TransferId)
		}
		return
	}

	if !s.state.filesAllowed() {
		s.rejectUpload(chunk.TransferId, "服务器未开启文件管理能力")
		return
	}

	if s.state.isReadOnly() {
		s.rejectUpload(chunk.TransferId, "服务器处于只读模式，禁止文件写入")
		return
	}

	upload := s.lookupUpload(chunk.TransferId)
	if upload == nil {
		// 每服务器并发上传 2；超出时直接拒绝首块，避免阻塞控制流。
		select {
		case s.uploadSlots <- struct{}{}:
		default:
			s.rejectUpload(chunk.TransferId, "并发上传已达到代理上限")
			return
		}

		var err error
		upload, err = s.startUpload(chunk)
		if err != nil {
			<-s.uploadSlots
			s.rejectUpload(chunk.TransferId, err.Error())
			return
		}

		upload.release = func() { <-s.uploadSlots }

		s.uploadsMu.Lock()
		s.uploads[chunk.TransferId] = upload
		s.uploadsMu.Unlock()

		s.uploadsWG.Add(1)
		go s.runUpload(chunk.TransferId, upload)
	}

	select {
	case upload.queue <- chunk:
	case <-s.ctx.Done():
	}
}

func (s *controlSession) rejectUpload(transferID string, reason string) {
	s.rememberRejected(transferID, reason)
	s.sendFileOp(transferID, false, reason)
}

func (s *controlSession) rememberRejected(transferID string, reason string) {
	s.rejectedMu.Lock()
	s.rejected[transferID] = reason
	s.rejectedMu.Unlock()
}

func (s *controlSession) isRejected(transferID string) bool {
	s.rejectedMu.Lock()
	defer s.rejectedMu.Unlock()
	_, ok := s.rejected[transferID]
	return ok
}

func (s *controlSession) clearRejected(transferID string) {
	s.rejectedMu.Lock()
	delete(s.rejected, transferID)
	s.rejectedMu.Unlock()
}

func (s *controlSession) startUpload(chunk *agentv1.FileUploadChunk) (*uploadState, error) {
	path, err := resolveWrite(chunk.Path)
	if err != nil {
		return nil, err
	}

	if !chunk.Overwrite {
		if _, statErr := os.Stat(path); statErr == nil {
			return nil, fmt.Errorf("目标文件已存在；如需覆盖请使用覆盖上传")
		}
	}

	file, err := os.CreateTemp(filepath.Dir(path), ".cardo-upload-*")
	if err != nil {
		return nil, err
	}

	s.recordUploadJournal(file.Name())

	return &uploadState{
		file:      file,
		path:      path,
		hasher:    sha256.New(),
		overwrite: chunk.Overwrite,
		queue:     make(chan *agentv1.FileUploadChunk, uploadQueueDepth),
	}, nil
}

func (s *controlSession) runUpload(transferID string, upload *uploadState) {
	defer s.uploadsWG.Done()

	for {
		select {
		case <-s.ctx.Done():
			s.abortUpload(transferID, upload)
			return
		case chunk, ok := <-upload.queue:
			if !ok {
				s.abortUpload(transferID, upload)
				return
			}

			if len(chunk.Data) > 0 {
				if _, err := upload.file.Write(chunk.Data); err != nil {
					s.finishUpload(transferID, upload, err)
					return
				}
				upload.hasher.Write(chunk.Data)
				upload.size += int64(len(chunk.Data))
			}

			if !chunk.Eof {
				continue
			}

			actual := hex.EncodeToString(upload.hasher.Sum(nil))
			if chunk.ExpectedSha256 != "" && !strings.EqualFold(chunk.ExpectedSha256, actual) {
				s.finishUpload(transferID, upload, fmt.Errorf("上传内容 SHA-256 校验失败"))
				return
			}

			// 覆盖上传的 expected_sha256 表示“原文件必须仍是这个哈希”，用于在线编辑冲突检测。
			if upload.overwrite && chunk.ExpectedSha256 != "" {
				existing, err := hashFileSHA256(upload.path)
				if err != nil {
					s.finishUpload(transferID, upload, fmt.Errorf("读取原文件失败: %w", err))
					return
				}
				if !strings.EqualFold(existing, chunk.ExpectedSha256) {
					s.finishUpload(transferID, upload, fmt.Errorf("原文件已被修改，拒绝覆盖"))
					return
				}
			}

			s.finishUpload(transferID, upload, nil)
			return
		}
	}
}

func (s *controlSession) finishUpload(transferID string, upload *uploadState, failure error) {
	s.removeUpload(transferID)
	tempName := upload.file.Name()
	_ = upload.file.Close()

	if failure == nil {
		if upload.overwrite {
			// 同目录 rename 原子替换：Unix 与 Windows 均由 rename 覆盖，禁止先删后改名。
		} else if _, statErr := os.Stat(upload.path); statErr == nil {
			failure = fmt.Errorf("目标文件已存在；如需覆盖请使用覆盖上传")
		}
	}

	if failure == nil {
		if err := os.Rename(tempName, upload.path); err != nil {
			failure = err
		}
	}

	if failure != nil {
		_ = os.Remove(tempName)
		s.rememberRejected(transferID, failure.Error())
		s.sendFileOp(transferID, false, failure.Error())
		return
	}

	s.sendFileOp(transferID, true, "")
}

func (s *controlSession) abortUpload(transferID string, upload *uploadState) {
	s.removeUpload(transferID)
	tempName := upload.file.Name()
	_ = upload.file.Close()
	_ = os.Remove(tempName)
}

func (s *controlSession) lookupUpload(transferID string) *uploadState {
	s.uploadsMu.Lock()
	defer s.uploadsMu.Unlock()
	return s.uploads[transferID]
}

func (s *controlSession) removeUpload(transferID string) {
	s.uploadsMu.Lock()
	upload := s.uploads[transferID]
	delete(s.uploads, transferID)
	s.uploadsMu.Unlock()

	if upload != nil && upload.release != nil {
		upload.release()
	}
}

func (s *controlSession) sendFileOp(transferID string, success bool, failure string) {
	result := &agentv1.FileOpResult{RequestId: transferID, Success: success, Error: failure}
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_FileOp{FileOp: result},
	})
}

// closeAllUploads 在会话结束时关闭所有队列并等待写协程退出。
func (s *controlSession) closeAllUploads() {
	s.uploadsMu.Lock()
	for id, upload := range s.uploads {
		if upload == nil {
			continue
		}
		close(upload.queue)
		delete(s.uploads, id)
	}
	s.uploadsMu.Unlock()

	s.rejectedMu.Lock()
	clear(s.rejected)
	s.rejectedMu.Unlock()

	s.uploadsWG.Wait()
}

func (s *controlSession) uploadJournalPath() string {
	return filepath.Join(filepath.Dir(s.cfg.CertPath), "uploads.journal")
}

func (s *controlSession) recordUploadJournal(tempPath string) {
	file, err := os.OpenFile(s.uploadJournalPath(), os.O_APPEND|os.O_CREATE|os.O_WRONLY, 0o600)
	if err != nil {
		return
	}
	defer file.Close()
	_, _ = file.WriteString(tempPath + "\n")
}

// sweepUploadJournal 在启动时清理上一次进程崩溃遗留的临时文件（只清理超过 1 小时的条目）。
func sweepUploadJournal(dataDir string) {
	journal := filepath.Join(dataDir, "uploads.journal")
	data, err := os.ReadFile(journal)
	if err != nil {
		return
	}

	cutoff := time.Now().Add(-time.Hour)
	for _, line := range strings.Split(string(data), "\n") {
		path := strings.TrimSpace(line)
		if path == "" {
			continue
		}

		info, statErr := os.Stat(path)
		if statErr != nil || !info.Mode().IsRegular() {
			continue
		}

		if info.ModTime().Before(cutoff) {
			_ = os.Remove(path)
		}
	}

	_ = os.Remove(journal)
}
