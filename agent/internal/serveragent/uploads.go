package serveragent

import (
	"crypto/rand"
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"fmt"
	"hash"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const uploadQueueDepth = 32

// uploadItem 是写协程的队列元素：数据块或 EOF。
type uploadItem struct {
	data   []byte
	end    bool
	sha256 string
	total  uint64
}

type uploadState struct {
	transferID string
	file       *os.File
	root       *os.Root
	rel        string
	tempRel    string
	path       string
	hasher     hash.Hash
	size       int64
	overwrite  bool
	baseSha256 string
	queue      chan uploadItem
	done       chan struct{}
	stopOnce   sync.Once
	rootOnce   sync.Once
	release    func()
	bulk       *bulkSession
}

func (u *uploadState) stop() {
	u.stopOnce.Do(func() { close(u.done) })
}

func (u *uploadState) closeRoot() {
	u.rootOnce.Do(func() { _ = u.root.Close() })
}

// handleFileUpload 只处理控制流上的元数据帧（路径/覆盖），数据与 EOF 走 bulk。
func (s *controlSession) handleFileUpload(chunk *agentv1.FileUploadChunk) {
	if s.isRejected(chunk.TransferId) {
		if chunk.Eof {
			s.clearRejected(chunk.TransferId)
		}
		return
	}

	if !s.state.filesAllowed() {
		s.rejectUpload(chunk.TransferId, "files_disabled", "服务器未开启文件管理能力")
		return
	}

	if s.state.isReadOnly() {
		s.rejectUpload(chunk.TransferId, "read_only", "服务器处于只读模式，禁止文件写入")
		return
	}

	bulk := s.currentBulk()
	if bulk == nil {
		s.rejectUpload(chunk.TransferId, "bulk_unavailable", "数据通道尚未就绪")
		return
	}

	upload := s.lookupUpload(chunk.TransferId)
	if upload == nil {
		// 每服务器并发上传 2；超出时直接拒绝首块，避免阻塞控制流。
		select {
		case s.uploadSlots <- struct{}{}:
		default:
			s.rejectUpload(chunk.TransferId, "quota_exceeded", "并发上传已达到代理上限")
			return
		}

		var err error
		upload, err = s.startUpload(chunk, bulk)
		if err != nil {
			<-s.uploadSlots
			s.rejectUpload(chunk.TransferId, agentErrorCode(err), err.Error())
			return
		}

		upload.release = func() { <-s.uploadSlots }
		bulk.ensureStream(chunk.TransferId, bulkStreamUpload)

		s.uploadsMu.Lock()
		s.uploads[chunk.TransferId] = upload
		s.uploadsMu.Unlock()

		s.uploadsWG.Add(1)
		go s.runUpload(chunk.TransferId, upload)

		// 控制元数据与 bulk 数据分属两条流，先到的数据块在这里补投。
		for _, pending := range s.takePendingUpload(chunk.TransferId) {
			s.enqueueUploadItem(upload, pending)
		}
	}

	// 兼容旧控制流上传：元数据帧可携带数据或 EOF。
	if len(chunk.Data) > 0 {
		s.enqueueUploadItem(upload, uploadItem{data: append([]byte(nil), chunk.Data...)})
	}

	if chunk.Eof {
		s.enqueueUploadItem(upload, uploadItem{end: true, sha256: chunk.ExpectedSha256})
	}
}

func (s *controlSession) handleUploadBulkData(transferID string, data []byte) {
	if s.isRejected(transferID) {
		return
	}

	upload := s.lookupUpload(transferID)
	if upload == nil {
		// 元数据可能仍在控制流队列中；先缓存，待元数据到达后按序补投。
		s.bufferUploadItem(transferID, uploadItem{data: data})
		return
	}

	s.enqueueUploadItem(upload, uploadItem{data: data})
}

func (s *controlSession) handleUploadBulkEnd(transferID, sha256 string, total uint64) {
	if s.isRejected(transferID) {
		s.clearRejected(transferID)
		return
	}

	upload := s.lookupUpload(transferID)
	if upload == nil {
		s.bufferUploadItem(transferID, uploadItem{end: true, sha256: sha256, total: total})
		return
	}

	s.enqueueUploadItem(upload, uploadItem{end: true, sha256: sha256, total: total})
}

const pendingUploadLimit = 64

func (s *controlSession) bufferUploadItem(transferID string, item uploadItem) {
	s.pendingMut.Lock()

	items := s.pendingUploads[transferID]
	if len(items) >= pendingUploadLimit {
		s.pendingMut.Unlock()
		return
	}

	s.pendingUploads[transferID] = append(items, item)
	s.pendingMut.Unlock()

	// 控制流可能在 lookup 与 buffer 之间完成注册并取走空列表；追加后必须再补一次，
	// 否则该数据块会永久滞留在 pendingUploads 里，最终表现为长度/SHA 不一致。
	if upload := s.lookupUpload(transferID); upload != nil {
		for _, pending := range s.takePendingUpload(transferID) {
			s.enqueueUploadItem(upload, pending)
		}
	}
}

func (s *controlSession) takePendingUpload(transferID string) []uploadItem {
	s.pendingMut.Lock()
	defer s.pendingMut.Unlock()

	items := s.pendingUploads[transferID]
	delete(s.pendingUploads, transferID)
	return items
}

func (s *controlSession) clearPendingUpload(transferID string) {
	s.pendingMut.Lock()
	delete(s.pendingUploads, transferID)
	s.pendingMut.Unlock()
}

func (s *controlSession) enqueueUploadItem(upload *uploadState, item uploadItem) {
	select {
	case upload.queue <- item:
	case <-upload.done:
	case <-s.ctx.Done():
	}
}

func (s *controlSession) rejectUpload(transferID, code, reason string) {
	s.rememberRejected(transferID, reason)
	s.clearPendingUpload(transferID)

	if bulk := s.currentBulk(); bulk != nil {
		bulk.removeStream(transferID)
	}

	s.sendFileOp(transferID, false, reason, code)
}

func (s *controlSession) rememberRejected(transferID string, reason string) {
	s.rejectedMu.Lock()
	if len(s.rejected) >= 1024 {
		clear(s.rejected)
	}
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

func ensureBaseHash(root *os.Root, rel, expected string) error {
	file, err := root.Open(rel)
	if err != nil {
		return &agentError{code: "file_conflict", message: "目标文件已不存在，无法覆盖"}
	}
	defer file.Close()

	hasher := sha256.New()
	if _, err := io.Copy(hasher, file); err != nil {
		return &agentError{code: "file_conflict", message: "读取目标文件失败，无法覆盖"}
	}

	actual := hex.EncodeToString(hasher.Sum(nil))
	if !strings.EqualFold(actual, expected) {
		return &agentError{code: "file_conflict", message: "文件已被其他会话修改"}
	}

	return nil
}

func (s *controlSession) startUpload(chunk *agentv1.FileUploadChunk, bulk *bulkSession) (*uploadState, error) {
	handle, err := openRootedWrite(chunk.Path)
	if err != nil {
		return nil, err
	}

	if !chunk.Overwrite {
		if _, statErr := handle.root.Stat(handle.rel); statErr == nil {
			handle.Close()
			return nil, &agentError{code: "file_exists", message: "目标文件已存在；如需覆盖请使用覆盖上传"}
		}
	} else if chunk.BaseSha256 != "" {
		if err := ensureBaseHash(handle.root, handle.rel, chunk.BaseSha256); err != nil {
			handle.Close()
			return nil, err
		}
	}

	file, tempRel, err := createUploadTemp(handle.root, filepath.Dir(handle.rel))
	if err != nil {
		handle.Close()
		return nil, err
	}

	s.recordUploadJournal(filepath.Join(handle.base, tempRel))

	return &uploadState{
		transferID: chunk.TransferId,
		file:       file,
		root:       handle.root,
		rel:        handle.rel,
		tempRel:    tempRel,
		path:       handle.path,
		hasher:     sha256.New(),
		overwrite:  chunk.Overwrite,
		baseSha256: chunk.BaseSha256,
		queue:      make(chan uploadItem, uploadQueueDepth),
		done:       make(chan struct{}),
		bulk:       bulk,
	}, nil
}

// createUploadTemp 在根目录句柄内创建临时文件，避免临时文件落在根目录之外。
func createUploadTemp(root *os.Root, dir string) (*os.File, string, error) {
	for attempt := 0; attempt < 16; attempt++ {
		var random [8]byte
		if _, err := rand.Read(random[:]); err != nil {
			return nil, "", err
		}

		name := filepath.Join(dir, ".cardo-upload-"+hex.EncodeToString(random[:]))
		file, err := root.OpenFile(name, os.O_RDWR|os.O_CREATE|os.O_EXCL, 0o600)
		if err == nil {
			return file, name, nil
		}

		if !errors.Is(err, fs.ErrExist) {
			return nil, "", err
		}
	}

	return nil, "", fmt.Errorf("创建上传临时文件失败")
}

func (s *controlSession) runUpload(transferID string, upload *uploadState) {
	defer s.uploadsWG.Done()

	for {
		select {
		case <-s.ctx.Done():
			s.abortUpload(transferID, upload)
			return
		case <-upload.done:
			s.abortUpload(transferID, upload)
			return
		case item := <-upload.queue:

			if len(item.data) > 0 {
				if _, err := upload.file.Write(item.data); err != nil {
					s.finishUpload(transferID, upload, err)
					return
				}

				upload.hasher.Write(item.data)
				upload.size += int64(len(item.data))
				upload.bulk.grantInbound(transferID, int64(len(item.data)))
			}

			if !item.end {
				continue
			}

			if item.total > 0 && int64(item.total) != upload.size {
				s.finishUpload(transferID, upload,
					&agentError{code: "invalid_request", message: fmt.Sprintf(
						"上传总长度不一致：收到 %d，写入 %d", item.total, upload.size)})
				return
			}

			actual := hex.EncodeToString(upload.hasher.Sum(nil))
			if item.sha256 != "" && !strings.EqualFold(item.sha256, actual) {
				s.finishUpload(transferID, upload,
					&agentError{code: "file_conflict", message: "上传内容 SHA-256 校验失败"})
				return
			}

			s.finishUpload(transferID, upload, nil)
			return
		}
	}
}

func (s *controlSession) finishUpload(transferID string, upload *uploadState, failure error) {
	upload.stop()
	s.clearPendingUpload(transferID)
	s.removeUpload(transferID)
	upload.bulk.removeStream(transferID)

	_ = upload.file.Close()

	if failure == nil && !upload.overwrite {
		if _, statErr := upload.root.Stat(upload.rel); statErr == nil {
			failure = &agentError{code: "file_exists", message: "目标文件已存在；如需覆盖请使用覆盖上传"}
		}
	}

	if failure == nil && upload.baseSha256 != "" {
		if err := ensureBaseHash(upload.root, upload.rel, upload.baseSha256); err != nil {
			failure = err
		}
	}

	if failure == nil {
		if err := upload.root.Rename(upload.tempRel, upload.rel); err != nil {
			failure = err
		}
	}

	if failure != nil {
		_ = upload.root.Remove(upload.tempRel)
		upload.closeRoot()
		s.rememberRejected(transferID, failure.Error())
		s.sendFileOp(transferID, false, failure.Error(), agentErrorCode(failure))
		return
	}

	upload.closeRoot()
	s.sendFileOp(transferID, true, "", "")
}

func (s *controlSession) abortUploadByID(transferID string) {
	if upload := s.lookupUpload(transferID); upload != nil {
		s.abortUpload(transferID, upload)
		return
	}

	s.clearPendingUpload(transferID)
}

func (s *controlSession) abortUpload(transferID string, upload *uploadState) {
	upload.stop()
	s.clearPendingUpload(transferID)
	s.removeUpload(transferID)
	upload.bulk.removeStream(transferID)

	_ = upload.file.Close()
	_ = upload.root.Remove(upload.tempRel)
	upload.closeRoot()
}

func (s *controlSession) abortUploadsWithBulk(bulk *bulkSession) {
	s.uploadsMu.Lock()

	var aborted []*uploadState

	for id, upload := range s.uploads {
		if upload.bulk == bulk {
			delete(s.uploads, id)
			aborted = append(aborted, upload)
		}
	}

	s.uploadsMu.Unlock()

	for _, upload := range aborted {
		upload.stop()
		s.clearPendingUpload(upload.transferID)

		if upload.release != nil {
			upload.release()
		}

		_ = upload.file.Close()
		_ = upload.root.Remove(upload.tempRel)
		upload.closeRoot()
	}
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

func (s *controlSession) sendFileOp(transferID string, success bool, failure string, code string) {
	result := &agentv1.FileOpResult{
		RequestId: transferID,
		Success:   success,
		Error:     failure,
		ErrorCode: code,
	}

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
		upload.stop()
		delete(s.uploads, id)
	}
	s.uploadsMu.Unlock()

	s.pendingMut.Lock()
	clear(s.pendingUploads)
	s.pendingMut.Unlock()

	s.rejectedMu.Lock()
	clear(s.rejected)
	s.rejectedMu.Unlock()

	s.uploadsWG.Wait()
}

func (s *controlSession) uploadJournalPath() string {
	return filepath.Join(filepath.Dir(s.cfg.CertPath), "uploads.journal")
}

func (s *controlSession) recordUploadJournal(tempPath string) {
	journal := s.uploadJournalPath()
	if info, err := os.Stat(journal); err == nil && info.Size() > 512*1024 {
		_ = os.Remove(journal)
	}

	file, err := os.OpenFile(journal, os.O_APPEND|os.O_CREATE|os.O_WRONLY, 0o600)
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
