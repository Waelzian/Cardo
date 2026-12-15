package agent

import (
	"context"
	"encoding/json"
	"log"
	"runtime"
	"time"

	"cardo-agent/internal/api"
	"cardo-agent/internal/client"
)

func (r *Runner) runHTTP(ctx context.Context) error {
	errCh := make(chan error, 2)
	go func() { errCh <- r.httpHeartbeatLoop(ctx) }()
	go func() { errCh <- r.httpClaimLoop(ctx) }()

	err := <-errCh
	if err == nil {
		return nil
	}
	if client.IsUnauthorized(err) {
		log.Printf("面板返回 401，代理证书已撤销或失效，停止运行。")
		return nil
	}
	if ctx.Err() != nil {
		return ctx.Err()
	}
	r.setLastFailure(err)
	return err
}

func (r *Runner) httpHeartbeatLoop(ctx context.Context) error {
	interval := time.Duration(r.cfg.HeartbeatSeconds) * time.Second
	if interval <= 0 {
		interval = 15 * time.Second
	}
	ticker := time.NewTicker(interval)
	defer ticker.Stop()

	for {
		if err := r.httpHeartbeat(ctx); err != nil {
			if client.IsUnauthorized(err) {
				return err
			}
			log.Printf("心跳失败: %v", err)
			r.setLastFailure(err)
		}

		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-ticker.C:
		}
	}
}

func (r *Runner) httpHeartbeat(ctx context.Context) error {
	manifest, err := r.runtime.Manifest()
	if err != nil {
		return err
	}
	raw, err := json.Marshal(manifest)
	if err != nil {
		return err
	}

	var response api.HeartbeatResponse
	if err := r.client.PostJSON(ctx, "/agent/v1/heartbeat", api.HeartbeatRequest{
		AgentVersion:   Version,
		OS:             runtime.GOOS,
		Arch:           runtime.GOARCH,
		Capabilities:   raw,
		ManagedPlugins: mustJSON(manifest.ManagedPlugins),
		StreamProxy:    mustJSON(manifest.StreamProxy),
		ConfigHash:     manifest.ConfigHash,
		LastError:      r.lastFailure(),
	}, &response); err != nil {
		return err
	}

	if err := r.reconcileOverlay(); err != nil {
		log.Printf("受管覆盖同步失败: %v", err)
		r.events.Add("overlay.sync_failed", err.Error(), nil)
	}
	r.clearLastFailure()
	return nil
}

func (r *Runner) httpClaimLoop(ctx context.Context) error {
	for {
		if ctx.Err() != nil {
			return ctx.Err()
		}

		var command *api.CommandEnvelope
		if err := r.client.PostJSON(ctx, "/agent/v1/commands/claim", api.ClaimRequest{WaitSeconds: 20}, &command); err != nil {
			if client.IsUnauthorized(err) {
				return err
			}
			log.Printf("领取命令失败: %v", err)
			r.setLastFailure(err)
			select {
			case <-ctx.Done():
				return ctx.Err()
			case <-time.After(3 * time.Second):
			}
			continue
		}
		if command == nil || command.ID == "" {
			continue
		}

		if cached, ok := r.cache.Get(command.ID); ok {
			if err := r.reportHTTPResult(ctx, command.ID, cached); err != nil {
				if client.IsUnauthorized(err) {
					return err
				}
				log.Printf("补报缓存结果失败: %v", err)
			} else {
				r.cache.MarkReported(command.ID)
			}
			continue
		}

		result := r.execute(ctx, *command)
		cached := r.cacheResult(command.ID, command.ID, result)
		if err := r.reportHTTPResult(ctx, command.ID, cached); err != nil {
			if client.IsUnauthorized(err) {
				return err
			}
			log.Printf("命令 %s 结果回报失败: %v", command.ID, err)
			r.events.Add("command.result_report_failed", err.Error(), map[string]any{"commandId": command.ID})
			continue
		}
		r.cache.MarkReported(command.ID)
	}
}

func (r *Runner) reportHTTPResult(ctx context.Context, commandID string, cached cachedResult) error {
	var result any
	if cached.ResultJSON != "" {
		_ = json.Unmarshal([]byte(cached.ResultJSON), &result)
	}
	var lastErr error
	for attempt := 0; attempt < 3; attempt++ {
		lastErr = r.client.PostJSON(
			ctx,
			"/agent/v1/commands/"+commandID+"/result",
			api.CommandResult{
				Status:    cached.Status,
				Result:    result,
				Error:     cached.Error,
				ErrorCode: cached.ErrorCode,
			},
			nil)
		if lastErr == nil || client.IsUnauthorized(lastErr) {
			return lastErr
		}
		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(time.Duration(attempt+1) * time.Second):
		}
	}
	return lastErr
}
