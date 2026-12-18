package agent

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net"
	"net/http"
	"strconv"
	"strings"
	"time"

	"cardo-agent/internal/api"
)

const maxRelayResponseBytes = 8 << 20

func isEphemeralCommand(kind string) bool {
	switch kind {
	case "apisix.admin", "apisix.metrics", "network.probe":
		return true
	default:
		return false
	}
}

type adminRelayPayload struct {
	Method    string `json:"method"`
	Path      string `json:"path"`
	Body      string `json:"body,omitempty"`
	APIKey    string `json:"apiKey,omitempty"`
	TimeoutMs int    `json:"timeoutMs,omitempty"`
}

type networkProbePayload struct {
	Host      string `json:"host"`
	Port      int    `json:"port"`
	TimeoutMs int    `json:"timeoutMs,omitempty"`
}

func (r *Runner) executeEphemeral(ctx context.Context, readOnly bool, command api.CommandEnvelope) api.CommandResult {
	switch command.Kind {
	case "apisix.admin":
		return r.relayApisixAdmin(ctx, readOnly, command.Payload)
	case "apisix.metrics":
		return r.relayApisixMetrics(ctx)
	case "network.probe":
		return r.probeNetwork(ctx, command.Payload)
	default:
		return api.CommandResult{
			Status:    "failed",
			Error:     "不支持的即时命令类型: " + command.Kind,
			ErrorCode: "unsupported_command",
		}
	}
}

func (r *Runner) relayApisixAdmin(ctx context.Context, readOnly bool, raw json.RawMessage) api.CommandResult {
	var payload adminRelayPayload
	if err := json.Unmarshal(raw, &payload); err != nil {
		return api.CommandResult{Status: "failed", Error: "解析 Admin 转发参数失败: " + err.Error(), ErrorCode: "invalid_payload"}
	}

	method := strings.ToUpper(strings.TrimSpace(payload.Method))
	switch method {
	case http.MethodGet, http.MethodHead:
	case http.MethodPut, http.MethodPost, http.MethodPatch, http.MethodDelete:
		if readOnly {
			return api.CommandResult{Status: "failed", Error: "网关代理处于只读模式，禁止执行写入请求。", ErrorCode: "read_only"}
		}
	default:
		return api.CommandResult{Status: "failed", Error: "不支持的 HTTP 方法: " + method, ErrorCode: "invalid_method"}
	}

	cleanPath, ok := sanitizeRelayPath(payload.Path, "apisix/admin/")
	if !ok {
		return api.CommandResult{Status: "failed", Error: "非法的 Admin API 路径。", ErrorCode: "invalid_path"}
	}

	timeout := boundTimeout(payload.TimeoutMs, 10*time.Second, 30*time.Second)
	targetURL := strings.TrimRight(r.cfg.Executor.AdminURL, "/") + "/" + cleanPath

	var bodyReader io.Reader
	if payload.Body != "" && method != http.MethodGet && method != http.MethodHead {
		bodyReader = bytes.NewBufferString(payload.Body)
	}

	reqCtx, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()

	req, err := http.NewRequestWithContext(reqCtx, method, targetURL, bodyReader)
	if err != nil {
		return api.CommandResult{Status: "failed", Error: "构造 Admin 请求失败: " + err.Error(), ErrorCode: "request_build_failed"}
	}
	if payload.APIKey != "" {
		req.Header.Set("X-API-KEY", payload.APIKey)
	}
	if bodyReader != nil {
		req.Header.Set("Content-Type", "application/json")
	}

	client := &http.Client{
		Timeout: timeout,
		CheckRedirect: func(_ *http.Request, _ []*http.Request) error {
			return http.ErrUseLastResponse
		},
	}

	resp, err := client.Do(req)
	if err != nil {
		code := "unreachable"
		if reqCtx.Err() != nil {
			code = "timeout"
		}
		return api.CommandResult{Status: "failed", Error: err.Error(), ErrorCode: code}
	}
	defer resp.Body.Close()

	bodyBytes, err := io.ReadAll(io.LimitReader(resp.Body, maxRelayResponseBytes+1))
	if err != nil {
		return api.CommandResult{Status: "failed", Error: "读取 Admin 响应失败: " + err.Error(), ErrorCode: "read_failed"}
	}
	if len(bodyBytes) > maxRelayResponseBytes {
		return api.CommandResult{Status: "failed", Error: "Admin 响应超过 8MiB 上限。", ErrorCode: "response_too_large"}
	}

	serverHeader := strings.Join(resp.Header.Values("Server"), " ")
	return api.CommandResult{
		Status: "succeeded",
		Result: map[string]any{
			"statusCode":   resp.StatusCode,
			"body":         string(bodyBytes),
			"serverHeader": serverHeader,
		},
	}
}

func (r *Runner) relayApisixMetrics(ctx context.Context) api.CommandResult {
	timeout := 5 * time.Second
	reqCtx, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()

	targetURL := strings.TrimRight(r.cfg.Executor.MetricsURL, "/") + "/apisix/prometheus/metrics"
	req, err := http.NewRequestWithContext(reqCtx, http.MethodGet, targetURL, nil)
	if err != nil {
		return api.CommandResult{Status: "failed", Error: "构造指标请求失败: " + err.Error(), ErrorCode: "request_build_failed"}
	}

	client := &http.Client{
		Timeout: timeout,
		CheckRedirect: func(_ *http.Request, _ []*http.Request) error {
			return http.ErrUseLastResponse
		},
	}
	resp, err := client.Do(req)
	if err != nil {
		return api.CommandResult{Status: "failed", Error: err.Error(), ErrorCode: "unreachable"}
	}
	defer resp.Body.Close()

	bodyBytes, err := io.ReadAll(io.LimitReader(resp.Body, maxRelayResponseBytes+1))
	if err != nil {
		return api.CommandResult{Status: "failed", Error: "读取指标响应失败: " + err.Error(), ErrorCode: "read_failed"}
	}
	if len(bodyBytes) > maxRelayResponseBytes {
		return api.CommandResult{Status: "failed", Error: "指标响应超过 8MiB 上限。", ErrorCode: "response_too_large"}
	}

	return api.CommandResult{
		Status: "succeeded",
		Result: map[string]any{
			"statusCode": resp.StatusCode,
			"body":       string(bodyBytes),
		},
	}
}

func (r *Runner) probeNetwork(ctx context.Context, raw json.RawMessage) api.CommandResult {
	var payload networkProbePayload
	if err := json.Unmarshal(raw, &payload); err != nil {
		return api.CommandResult{Status: "failed", Error: "解析探测参数失败: " + err.Error(), ErrorCode: "invalid_payload"}
	}

	host := strings.TrimSpace(payload.Host)
	if host == "" || len(host) > 253 || strings.ContainsAny(host, " \t\r\n/@") {
		return api.CommandResult{Status: "failed", Error: "目标主机地址不合法。", ErrorCode: "invalid_host"}
	}
	if payload.Port < 1 || payload.Port > 65535 {
		return api.CommandResult{Status: "failed", Error: "目标端口必须在 1-65535。", ErrorCode: "invalid_port"}
	}

	timeout := boundTimeout(payload.TimeoutMs, 3*time.Second, 5*time.Second)
	dialer := &net.Dialer{Timeout: timeout}
	start := time.Now()
	conn, err := dialer.DialContext(ctx, "tcp", net.JoinHostPort(host, strconv.Itoa(payload.Port)))
	latencyMs := time.Since(start).Milliseconds()

	if err != nil {
		return api.CommandResult{
			Status: "succeeded",
			Result: map[string]any{
				"reachable": false,
				"latencyMs": latencyMs,
				"error":     err.Error(),
			},
		}
	}
	_ = conn.Close()

	return api.CommandResult{
		Status: "succeeded",
		Result: map[string]any{
			"reachable": true,
			"latencyMs": latencyMs,
		},
	}
}

func sanitizeRelayPath(raw, requiredPrefix string) (string, bool) {
	trimmed := strings.TrimSpace(raw)
	trimmed = strings.TrimLeft(trimmed, "/")
	if !strings.HasPrefix(trimmed, requiredPrefix) {
		return "", false
	}
	if strings.Contains(trimmed, "..") ||
		strings.Contains(trimmed, "://") ||
		strings.ContainsAny(trimmed, " \t\r\n@\\") {
		return "", false
	}
	return trimmed, true
}

func boundTimeout(ms int, fallback, max time.Duration) time.Duration {
	if ms <= 0 {
		return fallback
	}
	d := time.Duration(ms) * time.Millisecond
	if d > max {
		return max
	}
	return d
}

func marshalCommandResult(result api.CommandResult) (string, error) {
	if result.Result == nil {
		return "", nil
	}
	data, err := json.Marshal(result.Result)
	if err != nil {
		return "", fmt.Errorf("序列化结果失败: %w", err)
	}
	return string(data), nil
}
