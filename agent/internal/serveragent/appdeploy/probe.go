package appdeploy

import (
	"context"
	"net"
	"net/http"
	"os/exec"
	"strconv"
	"time"
)

// probeHealth 执行进程健康检查：command 直接运行，http/tcp 由 Agent 原生探测。
func probeHealth(ctx context.Context, item processMeta) string {
	if item.HealthCheck == nil {
		return "none"
	}

	timeout := time.Duration(item.HealthCheck.TimeoutSeconds) * time.Second
	if timeout <= 0 {
		timeout = 3 * time.Second
	}

	checkCtx, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()

	switch item.HealthCheck.Type {
	case "http":
		if probeHTTP(checkCtx, item.HealthCheck.URL) {
			return "healthy"
		}
		return "unhealthy"

	case "tcp":
		if probeTCP(checkCtx, item.HealthCheck.Port, timeout) {
			return "healthy"
		}
		return "unhealthy"

	default:
		if len(item.HealthCheck.Command) == 0 {
			return "none"
		}

		command := exec.CommandContext(checkCtx, item.HealthCheck.Command[0], item.HealthCheck.Command[1:]...)
		command.Dir = item.WorkDir
		if err := command.Run(); err != nil {
			return "unhealthy"
		}
		return "healthy"
	}
}

func probeHTTP(ctx context.Context, url string) bool {
	if url == "" {
		return false
	}

	request, err := http.NewRequestWithContext(ctx, http.MethodGet, url, nil)
	if err != nil {
		return false
	}

	client := &http.Client{Timeout: 0}
	response, err := client.Do(request)
	if err != nil {
		return false
	}
	defer response.Body.Close()

	return response.StatusCode >= 200 && response.StatusCode < 400
}

func probeTCP(ctx context.Context, port int, timeout time.Duration) bool {
	if port <= 0 {
		return false
	}

	dialer := &net.Dialer{Timeout: timeout}
	conn, err := dialer.DialContext(ctx, "tcp", net.JoinHostPort("127.0.0.1", strconv.Itoa(port)))
	if err != nil {
		return false
	}
	_ = conn.Close()
	return true
}
