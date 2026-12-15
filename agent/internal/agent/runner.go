package agent

import (
	"context"
	"encoding/json"
	"errors"
	"log"
	"sync"
	"time"

	"cardo-agent/internal/api"
	"cardo-agent/internal/client"
	"cardo-agent/internal/config"
	agentruntime "cardo-agent/internal/runtime"
)

var Version = "0.1.0"

type Runner struct {
	cfg     *config.Config
	client  *client.Client
	runtime agentruntime.Runtime
	dataDir string

	events *eventStore
	cache  *resultCache

	mu            sync.Mutex
	lastError     string
	lastErrorCode string
	lastErrorAt   int64
	applyMu       sync.Mutex
}

func New(
	cfg *config.Config,
	httpClient *client.Client,
	instanceRuntime agentruntime.Runtime,
	dataDir string) *Runner {
	return &Runner{
		cfg:     cfg,
		client:  httpClient,
		runtime: instanceRuntime,
		dataDir: dataDir,
		events:  newEventStore(dataDir),
		cache:   newResultCache(dataDir),
	}
}

func (r *Runner) Run(ctx context.Context) error {
	runCtx, cancel := context.WithCancel(ctx)
	defer cancel()

	go r.renewalLoop(runCtx)

	if r.cfg.Protocol == config.ProtocolHTTP {
		return r.runHTTP(runCtx)
	}

	backoff := time.Second
	for {
		if runCtx.Err() != nil {
			return runCtx.Err()
		}

		started := time.Now()
		err := r.runSession(runCtx)
		if err == nil || errors.Is(err, errTerminated) || errors.Is(err, errDraining) || errors.Is(err, errUnauthorized) {
			if errors.Is(err, errUnauthorized) {
				log.Printf("面板已撤销或拒绝本代理证书，代理停止运行。")
			}
			if errors.Is(err, errDraining) {
				log.Printf("面板要求排空，代理已完成当前命令并退出。")
			}
			return nil
		}

		if runCtx.Err() != nil {
			return runCtx.Err()
		}

		log.Printf("网关代理会话中断: %v", err)
		r.events.Add("session.disconnected", err.Error(), nil)
		if time.Since(started) > time.Minute {
			backoff = time.Second
		}

		select {
		case <-runCtx.Done():
			return runCtx.Err()
		case <-time.After(backoff):
		}

		backoff *= 2
		if backoff > 30*time.Second {
			backoff = 30 * time.Second
		}
	}
}

func (r *Runner) setLastFailure(err error) {
	r.setLastFailureCode("operation_failed", err)
}

func (r *Runner) setLastFailureCode(code string, err error) {
	if err == nil {
		return
	}
	message := err.Error()
	if len(message) > 1000 {
		message = message[:1000]
	}
	now := time.Now().Unix()
	r.mu.Lock()
	r.lastError = message
	r.lastErrorCode = code
	r.lastErrorAt = now
	r.mu.Unlock()
	r.events.Add(code, message, nil)
}

func (r *Runner) clearLastFailure() {
	r.mu.Lock()
	r.lastError = ""
	r.lastErrorCode = ""
	r.lastErrorAt = 0
	r.mu.Unlock()
}

func (r *Runner) lastFailure() string {
	r.mu.Lock()
	defer r.mu.Unlock()
	return r.lastError
}

func (r *Runner) lastErrorInfo() (string, string, int64) {
	r.mu.Lock()
	defer r.mu.Unlock()
	return r.lastErrorCode, r.lastError, r.lastErrorAt
}

func (r *Runner) cacheResult(commandID, idempotencyKey string, result api.CommandResult) cachedResult {
	item := cachedResult{
		CommandID:      commandID,
		IdempotencyKey: idempotencyKey,
		Status:         result.Status,
		Error:          result.Error,
		ErrorCode:      result.ErrorCode,
		CompletedAt:    time.Now().UnixMilli(),
	}
	if result.Result != nil {
		if raw, err := json.Marshal(result.Result); err == nil {
			item.ResultJSON = string(raw)
		}
	}
	r.cache.Put(item)
	return item
}

func mustJSON(value any) json.RawMessage {
	data, _ := json.Marshal(value)
	return data
}

func contains(items []string, value string) bool {
	for _, item := range items {
		if item == value {
			return true
		}
	}
	return false
}
