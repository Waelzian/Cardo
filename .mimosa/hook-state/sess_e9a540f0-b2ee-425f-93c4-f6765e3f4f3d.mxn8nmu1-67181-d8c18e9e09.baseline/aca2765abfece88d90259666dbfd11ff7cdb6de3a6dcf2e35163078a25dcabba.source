package serveragent

import (
	"context"
	"errors"
	"fmt"
	"log"
	"strings"
	"sync"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const (
	bulkStreamDownload  uint32 = 1
	bulkStreamUpload    uint32 = 2
	bulkStreamTerminal  uint32 = 3
	bulkStreamLogs      uint32 = 4
	bulkStreamLogFollow uint32 = 5
)

const (
	bulkInitialWindow   = 1 << 20
	bulkCreditThreshold = bulkInitialWindow / 2
	bulkMaxPayload      = 256 * 1024
	bulkCreditTimeout   = 30 * time.Second
	bulkMinBackoff      = time.Second
	bulkMaxBackoff      = 30 * time.Second
)

var errBulkCreditTimeout = errors.New("等待面板信用窗口超时")

// agentError 是带稳定机器码的代理侧错误，供 FileOpResult 与 BulkFrame.ERROR 使用。
type agentError struct {
	code    string
	message string
}

func (e *agentError) Error() string { return e.message }

func agentErrorCode(err error) string {
	var coded *agentError
	if errors.As(err, &coded) {
		return coded.code
	}

	switch {
	case errors.Is(err, errBulkCreditTimeout), errors.Is(err, context.DeadlineExceeded):
		return "timeout"
	case errors.Is(err, context.Canceled):
		return "cancelled"
	}

	text := err.Error()

	switch {
	case strings.Contains(text, "not_supported"):
		return "not_supported"
	case strings.Contains(text, "根目录") || strings.Contains(text, "路径不在"):
		return "path_not_allowed"
	case strings.Contains(text, "路径"):
		return "invalid_request"
	}

	return "internal"
}

// bulkLoop 在控制会话存活期间独立重连数据通道；bulk 故障不会拆掉控制流。
func (r *Runner) bulkLoop(ctx context.Context, client agentv1.AgentControlClient, control *controlSession) {
	backoff := bulkMinBackoff

	for {
		if ctx.Err() != nil {
			return
		}

		err := r.bulkSession(ctx, client, control)
		if ctx.Err() != nil {
			return
		}

		log.Printf("代理数据通道中断: %v", err)

		select {
		case <-ctx.Done():
			return
		case <-time.After(backoff):
		}

		backoff *= 2
		if backoff > bulkMaxBackoff {
			backoff = bulkMaxBackoff
		}
	}
}

func (r *Runner) bulkSession(ctx context.Context, client agentv1.AgentControlClient, control *controlSession) error {
	stream, err := client.BulkSession(ctx)
	if err != nil {
		return fmt.Errorf("建立数据通道失败: %w", err)
	}

	runCtx, cancel := context.WithCancel(ctx)
	defer cancel()

	session := &bulkSession{
		ctx:     runCtx,
		client:  stream,
		control: control,
		streams: make(map[string]*bulkStream),
	}

	control.attachBulk(session)
	defer control.detachBulk(session)

	if err := session.send(&agentv1.BulkFrame{
		Kind:            agentv1.BulkFrame_HELLO,
		ProtocolVersion: 2,
	}); err != nil {
		return err
	}

	for {
		frame, err := stream.Recv()
		if err != nil {
			return fmt.Errorf("数据通道读取中断: %w", err)
		}

		session.dispatch(frame)
	}
}

type bulkSession struct {
	ctx     context.Context
	client  agentv1.AgentControl_BulkSessionClient
	control *controlSession

	sendMu sync.Mutex

	mu      sync.Mutex
	streams map[string]*bulkStream
}

type bulkStream struct {
	id  string
	typ uint32

	mu             sync.Mutex
	credit         int64
	waiters        []*bulkWaiter
	seq            uint64
	inboundSeq     uint64
	inboundAllowed int64
	inboundUsed    int64
}

type bulkWaiter struct {
	bytes int64
	ready chan struct{}
}

func newBulkStream(id string, typ uint32) *bulkStream {
	return &bulkStream{
		id:             id,
		typ:            typ,
		credit:         bulkInitialWindow,
		inboundAllowed: bulkInitialWindow,
	}
}

func (b *bulkSession) send(frame *agentv1.BulkFrame) error {
	b.sendMu.Lock()
	defer b.sendMu.Unlock()

	if err := b.ctx.Err(); err != nil {
		return err
	}

	return b.client.Send(frame)
}

// writeData 按 256KiB 分帧并逐帧等待信用；总字节提示用于下载的首帧 Content-Length。
func (b *bulkSession) writeData(ctx context.Context, id string, typ uint32, data []byte, totalHint uint64) error {
	stream := b.ensureStream(id, typ)

	for len(data) > 0 {
		size := len(data)
		if size > bulkMaxPayload {
			size = bulkMaxPayload
		}

		if err := stream.waitCredit(ctx, int64(size)); err != nil {
			return err
		}

		stream.mu.Lock()
		seq := stream.seq
		stream.seq++
		stream.mu.Unlock()

		frame := &agentv1.BulkFrame{
			Kind:       agentv1.BulkFrame_DATA,
			StreamId:   id,
			StreamType: typ,
			Seq:        seq,
			TotalBytes: totalHint,
			Payload:    data[:size],
		}

		if err := b.send(frame); err != nil {
			return err
		}

		data = data[size:]
	}

	return nil
}

func (b *bulkSession) writeEnd(id string, typ uint32, sha256 string, total uint64) error {
	err := b.send(&agentv1.BulkFrame{
		Kind:       agentv1.BulkFrame_END,
		StreamId:   id,
		StreamType: typ,
		Sha256:     sha256,
		TotalBytes: total,
	})

	b.removeStream(id)
	return err
}

func (b *bulkSession) writeError(id string, typ uint32, code string, message string) {
	_ = b.send(&agentv1.BulkFrame{
		Kind:         agentv1.BulkFrame_ERROR,
		StreamId:     id,
		StreamType:   typ,
		ErrorCode:    code,
		ErrorMessage: message,
	})

	b.removeStream(id)
}

func (b *bulkSession) dispatch(frame *agentv1.BulkFrame) {
	switch frame.Kind {
	case agentv1.BulkFrame_CREDIT:
		if stream := b.lookupStream(frame.StreamId); stream != nil {
			stream.grant(int64(frame.CreditBytes))
		}

	case agentv1.BulkFrame_DATA:
		stream := b.lookupStream(frame.StreamId)

		if stream == nil {
			switch frame.StreamType {
			case bulkStreamUpload, bulkStreamTerminal:
				// 控制流上的元数据/打开消息可能晚于首块数据到达，先建流并缓存。
				stream = b.ensureStream(frame.StreamId, frame.StreamType)
			default:
				b.writeError(frame.StreamId, frame.StreamType, "invalid_request", "未知的数据流。")
				return
			}
		}

		if stream.typ != frame.StreamType {
			b.writeError(frame.StreamId, frame.StreamType, "invalid_request", "数据流类型与注册类型不一致。")
			return
		}

		if !stream.acceptInboundSeq(frame.Seq) {
			b.writeError(frame.StreamId, frame.StreamType, "invalid_request", "数据帧序号不连续。")
			return
		}

		if !stream.reserveInbound(int64(len(frame.Payload))) {
			b.writeError(frame.StreamId, frame.StreamType, "credit_exceeded", "面板发送的数据超过信用窗口。")
			return
		}

		switch frame.StreamType {
		case bulkStreamUpload:
			b.control.handleUploadBulkData(frame.StreamId, append([]byte(nil), frame.Payload...))
		case bulkStreamTerminal:
			b.control.handleTerminalBulkInput(frame.StreamId, append([]byte(nil), frame.Payload...))
		}

	case agentv1.BulkFrame_END:
		if frame.StreamType == bulkStreamUpload {
			b.control.handleUploadBulkEnd(frame.StreamId, frame.Sha256, frame.TotalBytes)
		}

		b.removeStream(frame.StreamId)

	case agentv1.BulkFrame_ERROR:
		b.control.cancelOperation(frame.StreamId)
		// 服务端主动中止后必须清掉 rejected，否则同一会话内该 ID 的拒绝记录永远累积。
		b.control.clearRejected(frame.StreamId)

		switch frame.StreamType {
		case bulkStreamUpload:
			b.control.abortUploadByID(frame.StreamId)
		case bulkStreamTerminal:
			b.control.closeTerminalWith(frame.StreamId, -1, "panel_error")
		}

		b.removeStream(frame.StreamId)
	}
}

func (b *bulkSession) ensureStream(id string, typ uint32) *bulkStream {
	b.mu.Lock()
	defer b.mu.Unlock()

	if stream, ok := b.streams[id]; ok {
		return stream
	}

	stream := newBulkStream(id, typ)
	b.streams[id] = stream
	return stream
}

// replaceStream 用于同 ID 重开的场景：旧流实例的收尾不会误删新流。
func (b *bulkSession) replaceStream(id string, typ uint32) *bulkStream {
	stream := newBulkStream(id, typ)

	b.mu.Lock()
	b.streams[id] = stream
	b.mu.Unlock()

	return stream
}

func (b *bulkSession) lookupStream(id string) *bulkStream {
	b.mu.Lock()
	defer b.mu.Unlock()

	return b.streams[id]
}

func (b *bulkSession) removeStream(id string) {
	b.mu.Lock()
	delete(b.streams, id)
	b.mu.Unlock()
}

// removeStreamState 只移除指定的流实例，避免同 ID 重开时误删新流。
func (b *bulkSession) removeStreamState(id string, stream *bulkStream) {
	b.mu.Lock()
	if b.streams[id] == stream {
		delete(b.streams, id)
	}
	b.mu.Unlock()
}

// grantInbound 在消费端真正写入后补授信用。
func (b *bulkSession) grantInbound(id string, bytes int64) {
	stream := b.lookupStream(id)
	if stream == nil || bytes <= 0 {
		return
	}

	if credit := stream.consumeInbound(bytes); credit > 0 {
		_ = b.send(&agentv1.BulkFrame{
			Kind:        agentv1.BulkFrame_CREDIT,
			StreamId:    id,
			StreamType:  stream.typ,
			CreditBytes: uint64(credit),
		})
	}
}

func (s *bulkStream) waitCredit(ctx context.Context, bytes int64) error {
	s.mu.Lock()

	if s.credit >= bytes {
		s.credit -= bytes
		s.mu.Unlock()
		return nil
	}

	waiter := &bulkWaiter{bytes: bytes, ready: make(chan struct{})}
	s.waiters = append(s.waiters, waiter)
	s.mu.Unlock()

	timer := time.NewTimer(bulkCreditTimeout)
	defer timer.Stop()

	select {
	case <-waiter.ready:
		return nil
	case <-ctx.Done():
		s.removeWaiter(waiter)
		return ctx.Err()
	case <-timer.C:
		if s.removeWaiter(waiter) {
			return errBulkCreditTimeout
		}

		// 超时与 Grant 并发时，信用已授予并扣除，按成功继续。
		return nil
	}
}

func (s *bulkStream) grant(bytes int64) {
	if bytes <= 0 {
		return
	}

	s.mu.Lock()
	s.credit += bytes

	var ready []*bulkWaiter

	for len(s.waiters) > 0 {
		waiter := s.waiters[0]
		if s.credit < waiter.bytes {
			break
		}

		s.credit -= waiter.bytes
		s.waiters = s.waiters[1:]
		ready = append(ready, waiter)
	}

	s.mu.Unlock()

	for _, waiter := range ready {
		close(waiter.ready)
	}
}

func (s *bulkStream) removeWaiter(target *bulkWaiter) bool {
	s.mu.Lock()
	defer s.mu.Unlock()

	for i, waiter := range s.waiters {
		if waiter == target {
			s.waiters = append(s.waiters[:i], s.waiters[i+1:]...)
			return true
		}
	}

	return false
}

func (s *bulkStream) reserveInbound(bytes int64) bool {
	s.mu.Lock()
	defer s.mu.Unlock()

	if bytes > s.inboundAllowed {
		return false
	}

	s.inboundAllowed -= bytes
	return true
}

// acceptInboundSeq 校验面板数据帧序号严格连续，拒绝错序/重放帧。
func (s *bulkStream) acceptInboundSeq(seq uint64) bool {
	s.mu.Lock()
	defer s.mu.Unlock()

	if seq != s.inboundSeq {
		return false
	}

	s.inboundSeq++
	return true
}

func (s *bulkStream) consumeInbound(bytes int64) int64 {
	s.mu.Lock()
	defer s.mu.Unlock()

	s.inboundUsed += bytes
	if s.inboundUsed < bulkCreditThreshold {
		return 0
	}

	credit := s.inboundUsed
	s.inboundUsed = 0
	s.inboundAllowed += credit
	return credit
}
