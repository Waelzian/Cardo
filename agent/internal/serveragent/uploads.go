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
	"runtime"
	"strings"
	"sync"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const uploadQueueDepth = 32

// uploadOrderMu 让元数据注册与 bulk 数据/EOF 的入队保持同一顺序：
// 注册时在锁内抽出先到的 pending 数据，后续 bulk 数据只能在锁内追加，避免乱序。
var uploadOrderMu sync.Mutex

var uploadJournalMu sync.Mutex

// uploadItem 是写协程的队列元素：数据块或 EOF。
type uploadItem struct {
	data   []byte
	end    bool
	sha256 string
	total  uint64
}

type uploadState struct {
	transferID  string
	file        *os.File
	root        *os.Root
	rel         string
	tempRel     string
	path        string
	hasher      hash.Hash
	size        int64
	overwrite   bool
	baseSha256  string
	queue       chan uploadItem
	done        chan struct{}
	stopOnce    sync.Once
	rootOnce    sync.Once
	releaseOnce sync.Once
	release     func()
	bulk        *bulkSession
	lifecycleMu sync.Mutex
	finalized   bool
}

func (u *uploadState) stop() {
	u.stopOnce.Do(func() { close(u.done) })
}

func (u *uploadState) closeRoot() {
	u.rootOnce.Do(func() { _ = u.root.Close() })
}

func (u *uploadState) releaseSlot() {
	if u.release == nil {
		return
	}
	u.releaseOnce.Do(u.release)
}

func cleanupUploadArtifacts(upload *uploadState) {
	_ = upload.file.Close()
	_ = upload.root.Remove(upload.tempRel)
	upload.closeRoot()
}

// handleFileUpload 只处理控制流上的元数据帧（路径/覆盖），数据与 EOF 走 bulk。
func (s *controlSession) handleFileUpload(chunk *agentv1.FileUploadChunk) {
	if s.isRejected(chunk.TransferId) {
		if chunk.Eof {
			s.clearRejected(chunk.TransferId)
		}
		return
	}

	bulk := s.currentBulk()
	upload := s.lookupUpload(chunk.TransferId)

	if !s.state.filesAllowed() {
		failure := &agentError{code: "files_disabled", message: "服务器未开启文件管理能力"}
		if upload != nil {
			s.finishUpload(chunk.TransferId, upload, failure)
		} else {
			s.rejectUpload(chunk.TransferId, failure.code, failure.message)
		}
		return
	}

	if s.state.isReadOnly() {
		failure := &agentError{code: "read_only", message: "服务器处于只读模式，禁止文件写入"}
		if upload != nil {
			s.finishUpload(chunk.TransferId, upload, failure)
		} else {
			s.rejectUpload(chunk.TransferId, failure.code, failure.message)
		}
		return
	}

	if bulk == nil {
		failure := &agentError{code: "bulk_unavailable", message: "数据通道尚未就绪"}
		if upload != nil {
			s.finishUpload(chunk.TransferId, upload, failure)
		} else {
			s.rejectUpload(chunk.TransferId, failure.code, failure.message)
		}
		return
	}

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
			s.rejectUpload(chunk.TransferId, fileErrorCode(err), err.Error())
			return
		}

		upload.release = func() { <-s.uploadSlots }
		bulk.ensureStream(chunk.TransferId, bulkStreamUpload)

		uploadOrderMu.Lock()
		if !s.state.filesAllowed() || s.state.isReadOnly() {
			stateFailure := &agentError{code: "files_disabled", message: "服务器未开启文件管理能力"}
			if s.state.filesAllowed() {
				stateFailure = &agentError{code: "read_only", message: "服务器处于只读模式，禁止文件写入"}
			}
			uploadOrderMu.Unlock()
			cleanupUploadArtifacts(upload)
			upload.releaseSlot()
			s.rejectUpload(chunk.TransferId, stateFailure.code, stateFailure.message)
			return
		}

		s.uploadsMu.Lock()
		s.uploads[chunk.TransferId] = upload
		s.uploadsMu.Unlock()

		s.uploadsWG.Add(1)
		go s.runUpload(chunk.TransferId, upload)

		// 控制元数据与 bulk 数据分属两条流，先到的数据块在这里按原顺序补投。
		for _, pending := range s.takePendingUpload(chunk.TransferId) {
			s.enqueueUploadItem(upload, pending)
		}

		if len(chunk.Data) > 0 {
			s.enqueueUploadItem(upload, uploadItem{data: append([]byte(nil), chunk.Data...)})
		}
		if chunk.Eof {
			s.enqueueUploadItem(upload, uploadItem{end: true, sha256: chunk.ExpectedSha256})
		}
		uploadOrderMu.Unlock()
		return
	}

	uploadOrderMu.Lock()
	if len(chunk.Data) > 0 {
		s.enqueueUploadItem(upload, uploadItem{data: append([]byte(nil), chunk.Data...)})
	}
	if chunk.Eof {
		s.enqueueUploadItem(upload, uploadItem{end: true, sha256: chunk.ExpectedSha256})
	}
	uploadOrderMu.Unlock()
}

func (s *controlSession) handleUploadBulkData(transferID string, data []byte) {
	if s.isRejected(transferID) {
		return
	}

	uploadOrderMu.Lock()
	upload := s.lookupUpload(transferID)
	if upload == nil {
		// 元数据可能仍在控制流队列中；先缓存，待元数据到达后按序补投。
		s.bufferUploadItemLocked(transferID, uploadItem{data: data})
		uploadOrderMu.Unlock()
		return
	}

	s.enqueueUploadItem(upload, uploadItem{data: data})
	uploadOrderMu.Unlock()
}

func (s *controlSession) handleUploadBulkEnd(transferID, sha256 string, total uint64) {
	if s.isRejected(transferID) {
		s.clearRejected(transferID)
		return
	}

	uploadOrderMu.Lock()
	upload := s.lookupUpload(transferID)
	if upload == nil {
		s.bufferUploadItemLocked(transferID, uploadItem{end: true, sha256: sha256, total: total})
		uploadOrderMu.Unlock()
		return
	}

	s.enqueueUploadItem(upload, uploadItem{end: true, sha256: sha256, total: total})
	uploadOrderMu.Unlock()
}

const pendingUploadLimit = 64

// bufferUploadItemLocked 要求调用方持有 uploadOrderMu，保证与注册时的 pending 抽取互斥。
func (s *controlSession) bufferUploadItemLocked(transferID string, item uploadItem) {
	if s.isRejected(transferID) {
		return
	}

	s.pendingMut.Lock()
	items := s.pendingUploads[transferID]
	if len(items) >= pendingUploadLimit {
		s.pendingMut.Unlock()
		return
	}

	s.pendingUploads[transferID] = append(items, item)
	s.pendingMut.Unlock()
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
	uploadOrderMu.Lock()
	s.rememberRejected(transferID, reason)
	s.clearPendingUpload(transferID)
	uploadOrderMu.Unlock()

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

// inspectUploadTarget 在锁内检查目标：拒绝符号链接与非普通文件，并返回已有文件的权限位。
func inspectUploadTarget(root *os.Root, rel string, overwrite bool) (os.FileMode, bool, error) {
	info, err := root.Lstat(rel)
	if err != nil {
		if errors.Is(err, fs.ErrNotExist) {
			return 0, false, nil
		}
		return 0, false, err
	}

	if !overwrite {
		return 0, true, &agentError{code: "file_exists", message: "目标文件已存在；如需覆盖请使用覆盖上传"}
	}

	if info.Mode()&os.ModeSymlink != 0 {
		return 0, true, &agentError{code: "file_conflict", message: "目标为符号链接不支持覆盖"}
	}

	if !info.Mode().IsRegular() {
		return 0, true, &agentError{code: "file_conflict", message: "目标不是普通文件，无法覆盖"}
	}

	return info.Mode().Perm(), true, nil
}

func (s *controlSession) startUpload(chunk *agentv1.FileUploadChunk, bulk *bulkSession) (*uploadState, error) {
	handle, err := openRootedWrite(chunk.Path)
	if err != nil {
		return nil, err
	}

	unlock := lockPaths(handle.path)
	_, _, targetErr := inspectUploadTarget(handle.root, handle.rel, chunk.Overwrite)
	if targetErr == nil && chunk.Overwrite && chunk.BaseSha256 != "" {
		targetErr = ensureBaseHash(handle.root, handle.rel, chunk.BaseSha256)
	}
	unlock()

	if targetErr != nil {
		handle.Close()
		return nil, targetErr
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
		if !s.state.filesAllowed() {
			s.finishUpload(
				transferID,
				upload,
				&agentError{code: "files_disabled", message: "服务器未开启文件管理能力"})
			return
		}

		if s.state.isReadOnly() {
			s.finishUpload(
				transferID,
				upload,
				&agentError{code: "read_only", message: "服务器处于只读模式，禁止文件写入"})
			return
		}

		select {
		case <-s.ctx.Done():
			s.abortUpload(transferID, upload)
			return
		case <-upload.done:
			s.abortUpload(transferID, upload)
			return
		case item := <-upload.queue:

			if len(item.data) > 0 {
				upload.lifecycleMu.Lock()
				if upload.finalized {
					upload.lifecycleMu.Unlock()
					return
				}
				_, writeErr := upload.file.Write(item.data)
				upload.lifecycleMu.Unlock()

				if writeErr != nil {
					s.finishUpload(transferID, upload, writeErr)
					return
				}

				upload.hasher.Write(item.data)
				upload.size += int64(len(item.data))
				if upload.bulk != nil {
					upload.bulk.grantInbound(transferID, int64(len(item.data)))
				}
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
	upload.lifecycleMu.Lock()
	if upload.finalized {
		upload.lifecycleMu.Unlock()
		return
	}
	upload.finalized = true

	upload.stop()
	s.clearPendingUpload(transferID)
	s.removeUpload(transferID)
	if upload.bulk != nil {
		upload.bulk.removeStream(transferID)
	}
	_ = upload.file.Close()

	if failure == nil {
		if !s.state.filesAllowed() {
			failure = &agentError{code: "files_disabled", message: "服务器未开启文件管理能力"}
		} else if s.state.isReadOnly() {
			failure = &agentError{code: "read_only", message: "服务器处于只读模式，禁止文件写入"}
		}
	}

	if failure == nil {
		unlock := lockPaths(upload.path)
		perm, exists, inspectErr := inspectUploadTarget(upload.root, upload.rel, upload.overwrite)
		if inspectErr != nil {
			failure = inspectErr
		} else if upload.baseSha256 != "" {
			if err := ensureBaseHash(upload.root, upload.rel, upload.baseSha256); err != nil {
				failure = err
			}
		}

		if failure == nil && exists && runtime.GOOS != "windows" {
			if err := upload.root.Chmod(upload.tempRel, perm); err != nil {
				failure = fmt.Errorf("保留目标文件权限失败: %w", err)
			}
		}

		if failure == nil {
			if err := upload.root.Rename(upload.tempRel, upload.rel); err != nil {
				failure = err
			}
		}
		unlock()
	}

	if failure != nil {
		_ = upload.root.Remove(upload.tempRel)
		upload.closeRoot()
		upload.lifecycleMu.Unlock()
		upload.releaseSlot()
		s.rememberRejected(transferID, failure.Error())
		s.sendFileOp(transferID, false, failure.Error(), fileErrorCode(failure))
		return
	}

	upload.closeRoot()
	upload.lifecycleMu.Unlock()
	upload.releaseSlot()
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
	upload.lifecycleMu.Lock()
	if upload.finalized {
		upload.lifecycleMu.Unlock()
		return
	}
	upload.finalized = true

	upload.stop()
	s.clearPendingUpload(transferID)
	s.removeUpload(transferID)
	if upload.bulk != nil {
		upload.bulk.removeStream(transferID)
	}
	cleanupUploadArtifacts(upload)
	upload.lifecycleMu.Unlock()
	upload.releaseSlot()
}

// abortActiveUploads 在会话配置切换（只读/关闭文件能力）时中止所有在传上传。
// 由会话配置处理逻辑调用，明确向面板回失败且绝不发送成功。
func (s *controlSession) abortActiveUploads(reason string) {
	code, message := uploadAbortReason(reason)
	if code == "cancelled" {
		if !s.state.filesAllowed() {
			code, message = "files_disabled", "服务器已关闭文件管理能力，上传已中止。"
		} else if s.state.isReadOnly() {
			code, message = "read_only", "服务器切换为只读模式，上传已中止。"
		}
	}

	s.uploadsMu.Lock()
	uploads := make([]*uploadState, 0, len(s.uploads))
	for id, upload := range s.uploads {
		if upload == nil {
			continue
		}
		delete(s.uploads, id)
		uploads = append(uploads, upload)
	}
	s.uploadsMu.Unlock()

	for _, upload := range uploads {
		upload.lifecycleMu.Lock()
		if upload.finalized {
			upload.lifecycleMu.Unlock()
			upload.releaseSlot()
			continue
		}
		upload.finalized = true

		upload.stop()
		s.clearPendingUpload(upload.transferID)
		if upload.bulk != nil {
			upload.bulk.removeStream(upload.transferID)
		}
		cleanupUploadArtifacts(upload)
		upload.lifecycleMu.Unlock()
		upload.releaseSlot()

		s.rememberRejected(upload.transferID, message)
		s.sendFileOp(upload.transferID, false, message, code)
	}
}

func uploadAbortReason(reason string) (string, string) {
	switch strings.ToLower(strings.TrimSpace(reason)) {
	case "read_only", "server_read_only":
		return "read_only", "服务器切换为只读模式，上传已中止。"
	case "files_disabled":
		return "files_disabled", "服务器已关闭文件管理能力，上传已中止。"
	default:
		return "cancelled", "服务器配置已变更，上传已中止。"
	}
}

func (s *controlSession) abortUploadsWithBulk(bulk *bulkSession) {
	s.uploadsMu.Lock()

	var aborted []*uploadState

	for id, upload := range s.uploads {
		if upload != nil && upload.bulk == bulk {
			delete(s.uploads, id)
			aborted = append(aborted, upload)
		}
	}

	s.uploadsMu.Unlock()

	for _, upload := range aborted {
		upload.lifecycleMu.Lock()
		if upload.finalized {
			upload.lifecycleMu.Unlock()
			upload.releaseSlot()
			continue
		}
		upload.finalized = true

		upload.stop()
		s.clearPendingUpload(upload.transferID)
		cleanupUploadArtifacts(upload)
		upload.lifecycleMu.Unlock()
		upload.releaseSlot()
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

	if upload != nil {
		upload.releaseSlot()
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
	uploads := make([]*uploadState, 0, len(s.uploads))
	for id, upload := range s.uploads {
		if upload != nil {
			uploads = append(uploads, upload)
		}
		delete(s.uploads, id)
	}
	s.uploadsMu.Unlock()

	for _, upload := range uploads {
		upload.lifecycleMu.Lock()
		if upload.finalized {
			upload.lifecycleMu.Unlock()
			upload.releaseSlot()
			continue
		}
		upload.finalized = true

		upload.stop()
		s.clearPendingUpload(upload.transferID)
		cleanupUploadArtifacts(upload)
		upload.lifecycleMu.Unlock()
		upload.releaseSlot()
	}

	s.pendingMut.Lock()
	clear(s.pendingUploads)
	s.pendingMut.Unlock()

	s.rejectedMu.Lock()
	clear(s.rejected)
	s.rejectedMu.Unlock()

	s.uploadsWG.Wait()
}

func (s *controlSession) uploadJournalPath() string {
	if s.dataDir != "" {
		return filepath.Join(s.dataDir, "uploads.journal")
	}
	return filepath.Join(filepath.Dir(s.cfg.CertPath), "uploads.journal")
}

func (s *controlSession) recordUploadJournal(tempPath string) {
	journal := s.uploadJournalPath()

	uploadJournalMu.Lock()
	defer uploadJournalMu.Unlock()

	entries := make([]string, 0, 16)
	if data, err := os.ReadFile(journal); err == nil {
		for _, line := range strings.Split(string(data), "\n") {
			path := strings.TrimSpace(line)
			if path == "" || path == tempPath {
				continue
			}
			// 只保留仍存在的临时文件，顺带压缩日记体积，避免无限增长。
			if info, statErr := os.Lstat(path); statErr == nil && info.Mode().IsRegular() {
				entries = append(entries, path)
			}
		}
	}

	entries = append(entries, tempPath)
	_ = os.WriteFile(journal, []byte(strings.Join(entries, "\n")+"\n"), 0o600)
}

// sweepUploadJournal 在启动时清理上一次进程崩溃遗留的临时文件。
// 启动阶段尚未接收任何上传，日记里的条目全部属于上一进程，按条目清理；
// 仅当条目确实不存在或已删除时才移除日记记录，失败条目保留供下次重试。
func sweepUploadJournal(dataDir string) {
	journal := filepath.Join(dataDir, "uploads.journal")
	data, err := os.ReadFile(journal)
	if err != nil {
		return
	}

	remaining := make([]string, 0)
	for _, line := range strings.Split(string(data), "\n") {
		path := strings.TrimSpace(line)
		if path == "" {
			continue
		}

		info, statErr := os.Lstat(path)
		if statErr != nil {
			if !os.IsNotExist(statErr) {
				remaining = append(remaining, path)
			}
			continue
		}

		if !info.Mode().IsRegular() {
			remaining = append(remaining, path)
			continue
		}

		if removeErr := os.Remove(path); removeErr != nil && !os.IsNotExist(removeErr) {
			remaining = append(remaining, path)
		}
	}

	if len(remaining) > 0 {
		_ = os.WriteFile(journal, []byte(strings.Join(remaining, "\n")+"\n"), 0o600)
		return
	}

	_ = os.Remove(journal)
}
