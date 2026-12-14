package dockerapi

import (
	"context"
	"fmt"
	"io"
	"sync"
	"time"

	"github.com/moby/moby/client"
)

// ExecTerminal 把一个 docker exec PTY 适配成终端读写接口。
// Read 直接读劫持连接；Wait 轮询 exec 状态直到退出或连接关闭。
type ExecTerminal struct {
	api      *client.Client
	id       string
	response client.ExecAttachResult

	closeOnce sync.Once
	closed    chan struct{}
	closeMu   sync.Mutex
	closeErr  error
}

func (t *ExecTerminal) Read(p []byte) (int, error) {
	return t.response.Reader.Read(p)
}

func (t *ExecTerminal) Write(p []byte) (int, error) {
	return t.response.Conn.Write(p)
}

func (t *ExecTerminal) Resize(cols, rows int) error {
	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()

	_, err := t.api.ExecResize(ctx, t.id, client.ExecResizeOptions{
		Height: uint(rows),
		Width:  uint(cols),
	})
	if err != nil {
		return fmt.Errorf("调整容器终端大小失败: %w", err)
	}
	return nil
}

func (t *ExecTerminal) Close() error {
	t.closeOnce.Do(func() {
		t.response.Close()
		close(t.closed)
	})
	return nil
}

// Wait 轮询 exec 状态；连接被关闭时返回最近一次已知状态。
func (t *ExecTerminal) Wait() (int, error) {
	ticker := time.NewTicker(300 * time.Millisecond)
	defer ticker.Stop()

	for {
		select {
		case <-t.closed:
			return t.lastExitCode(), io.EOF
		case <-ticker.C:
			ctx, cancel := context.WithTimeout(context.Background(), 3*time.Second)
			result, err := t.api.ExecInspect(ctx, t.id, client.ExecInspectOptions{})
			cancel()
			if err != nil {
				return -1, err
			}

			if !result.Running {
				t.closeMu.Lock()
				t.closeErr = nil
				t.closeMu.Unlock()
				_ = t.Close()
				return result.ExitCode, nil
			}
		}
	}
}

func (t *ExecTerminal) lastExitCode() int {
	t.closeMu.Lock()
	defer t.closeMu.Unlock()
	return -1
}
