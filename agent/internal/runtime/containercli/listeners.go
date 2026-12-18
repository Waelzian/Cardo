package containercli

import (
	"context"
	"fmt"
	"net"
	"strings"
	"time"

	"cardo-agent/internal/api"
	"cardo-agent/internal/apisixtpl"
	"cardo-agent/internal/runtime"
)

// EnsureListeners 只校验端口是否属于声明段并已发布到宿主；不重建容器。
func (e *Executor) EnsureListeners(listeners []api.Listener) error {
	info, snap, err := e.probe()
	if err != nil {
		return err
	}
	if !info.Resource.Running {
		return runtime.NewReason(
			"container_not_running",
			"APISIX 容器未运行，无法应用四层监听。",
			map[string]any{"container": e.opts.Container})
	}

	start, end := e.opts.StreamPortRangeStart, e.opts.StreamPortRangeEnd
	if start > 0 && end >= start {
		var outOfRange []int
		for _, listener := range listeners {
			if listener.Port < start || listener.Port > end {
				outOfRange = append(outOfRange, listener.Port)
			}
		}
		if len(outOfRange) > 0 {
			return runtime.NewReason(
				"port_out_of_range",
				"监听端口超出实例声明的四层端口段。",
				map[string]any{"ports": outOfRange, "range": fmt.Sprintf("%d-%d", start, end)})
		}
	}

	mappings := listenerMappings(snap.ports)
	var (
		missing   []string
		published []int
	)
	seen := map[int]bool{}
	for _, port := range snap.ports {
		if !seen[port.ContainerPort] {
			seen[port.ContainerPort] = true
			published = append(published, port.ContainerPort)
		}
	}

	for _, listener := range listeners {
		protocol := listener.Protocol
		if protocol == "" {
			protocol = "tcp"
		}
		if _, ok := mappings[fmt.Sprintf("%s/%d", protocol, listener.Port)]; !ok {
			missing = append(missing, fmt.Sprintf("%s/%d", protocol, listener.Port))
		}
	}

	if len(missing) > 0 {
		return runtime.NewReason(
			"port_not_published",
			"监听端口未发布到宿主；请扩容端口段并重新部署，代理不会重建容器。",
			map[string]any{"missing": missing, "published": published})
	}
	return nil
}

func (e *Executor) ApplyStreamProfile(ctx context.Context, listeners []api.Listener) ([]api.Step, error) {
	var steps []api.Step
	if !e.writableFile(e.opts.ConfigPath) {
		return steps, runtime.NewReason(
			"config_read_only",
			"配置目录只读，无法应用四层监听。",
			map[string]any{"path": e.opts.ConfigPath})
	}

	backupDir, err := e.backupConfig(ctx)
	if err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "backup", Status: "succeeded"})

	if err := e.EnsureListeners(listeners); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "precheck", Status: "succeeded"})

	configData, err := e.ReadConfig()
	if err != nil {
		return steps, err
	}
	doc, err := apisixtpl.Parse(configData)
	if err != nil {
		return steps, err
	}
	doc.SetStreamListeners(listeners)

	if err := e.WriteConfig(ctx, doc); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "install", Status: "succeeded"})

	if err := e.reload(ctx); err != nil {
		return steps, e.restoreConfigAfterFailure(backupDir, err)
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})

	if err := e.verifyListeners(ctx, listeners); err != nil {
		return steps, e.restoreConfigAfterFailure(backupDir, err)
	}
	steps = append(steps, api.Step{Stage: "verify", Status: "succeeded"})
	return steps, nil
}

func (e *Executor) restoreConfigAfterFailure(backupDir string, cause error) error {
	cleanupCtx, cancel := context.WithTimeout(context.Background(), 15*time.Second)
	defer cancel()

	if err := e.restoreConfigBackup(cleanupCtx, backupDir); err != nil {
		return fmt.Errorf("%w (恢复配置备份失败: %v)", cause, err)
	}
	_ = e.reload(cleanupCtx)
	return cause
}

func (e *Executor) RollbackStreamProfile(ctx context.Context) ([]api.Step, error) {
	var steps []api.Step
	if err := e.restoreLatestConfig(ctx); err != nil {
		return steps, err
	}
	if err := e.reload(ctx); err != nil {
		return steps, err
	}
	return append(steps, api.Step{Stage: "rollback", Status: "succeeded"}), nil
}

func (e *Executor) Reload(ctx context.Context) ([]api.Step, error) {
	if err := e.reload(ctx); err != nil {
		return nil, err
	}
	return []api.Step{{Stage: "reload", Status: "succeeded"}}, nil
}

func (e *Executor) Restart(ctx context.Context) ([]api.Step, error) {
	if err := e.restart(ctx); err != nil {
		return nil, err
	}
	return []api.Step{{Stage: "restart", Status: "succeeded"}}, nil
}

func (e *Executor) verifyListeners(ctx context.Context, listeners []api.Listener) error {
	_, snap, err := e.probe()
	if err != nil {
		return err
	}
	mappings := listenerMappings(snap.ports)

	for _, listener := range listeners {
		protocol := listener.Protocol
		if protocol == "" {
			protocol = "tcp"
		}
		mapping, ok := mappings[fmt.Sprintf("%s/%d", protocol, listener.Port)]
		if !ok {
			return runtime.NewReason(
				"port_not_published",
				"监听端口没有宿主映射。",
				map[string]any{"port": listener.Port, "protocol": protocol})
		}

		if protocol == "udp" {
			if err := e.waitUDPListener(ctx, listener.Port); err != nil {
				return runtime.NewReason(
					"listener_unreachable",
					"UDP 监听端口未在容器内生效。",
					map[string]any{"port": listener.Port, "reason": err.Error()})
			}
			continue
		}

		if err := waitReachable(ctx, dialAddress(mapping)); err != nil {
			return runtime.NewReason(
				"listener_unreachable",
				"监听端口在宿主不可连通。",
				map[string]any{"address": dialAddress(mapping), "reason": err.Error()})
		}
	}
	return nil
}

func (e *Executor) waitUDPListener(ctx context.Context, port int) error {
	for attempt := 0; attempt < 10; attempt++ {
		active, err := e.udpListenerActive(ctx, port)
		if err != nil {
			return err
		}
		if active {
			return nil
		}
		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(500 * time.Millisecond):
		}
	}
	return fmt.Errorf("等待 UDP 端口 %d 监听超时", port)
}

func (e *Executor) udpListenerActive(ctx context.Context, port int) (bool, error) {
	suffix := fmt.Sprintf(":%04X", port)

	for _, path := range []string{"/proc/net/udp", "/proc/net/udp6"} {
		output, err := e.outputCtx(ctx, "exec", e.opts.Container, "cat", path)
		if err != nil {
			if ctx.Err() != nil {
				return false, ctx.Err()
			}
			continue
		}

		lines := strings.Split(output, "\n")
		for _, line := range lines[1:] {
			fields := strings.Fields(line)
			if len(fields) >= 2 && strings.HasSuffix(strings.ToUpper(fields[1]), suffix) {
				return true, nil
			}
		}
	}

	return false, nil
}

func waitReachable(ctx context.Context, address string) error {
	var lastErr error
	for attempt := 0; attempt < 10; attempt++ {
		if ctx.Err() != nil {
			return ctx.Err()
		}
		dialer := &net.Dialer{Timeout: time.Second}
		conn, err := dialer.DialContext(ctx, "tcp", address)
		if err == nil {
			_ = conn.Close()
			return nil
		}
		lastErr = err
		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(500 * time.Millisecond):
		}
	}
	return lastErr
}

func (e *Executor) restart(ctx context.Context) error {
	if err := e.runCtx(ctx, "restart", e.opts.Container); err != nil {
		return err
	}
	return e.waitRunning(ctx)
}

func (e *Executor) reload(ctx context.Context) error {
	if err := e.execCtx(ctx, "apisix", "reload"); err == nil {
		return nil
	}
	if ctx.Err() != nil {
		return ctx.Err()
	}
	return e.restart(ctx)
}

func (e *Executor) waitRunning(ctx context.Context) error {
	deadline := time.Now().Add(30 * time.Second)
	for time.Now().Before(deadline) {
		if ctx.Err() != nil {
			return ctx.Err()
		}
		info, err := e.inspect()
		if err == nil && info.State.Running {
			return nil
		}
		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(time.Second):
		}
	}
	return runtime.NewReason(
		"container_not_running",
		"APISIX 容器未在超时内恢复运行。",
		map[string]any{"container": e.opts.Container})
}

func listenerPorts(listeners []api.Listener) (tcp []int, udp []int) {
	for _, listener := range listeners {
		if listener.Protocol == "udp" {
			udp = append(udp, listener.Port)
			continue
		}
		tcp = append(tcp, listener.Port)
	}
	return tcp, udp
}

func tcpItems(listeners []api.Listener) []any {
	var items []any
	for _, listener := range listeners {
		if listener.Protocol == "udp" {
			continue
		}
		item := map[string]any{"addr": listener.Port}
		if listener.Tls {
			item["tls"] = true
		}
		if listener.TlsPassthrough {
			item["tlsPassthrough"] = true
		}
		items = append(items, item)
	}
	return items
}

func udpItems(listeners []api.Listener) []any {
	var items []any
	for _, listener := range listeners {
		if listener.Protocol == "udp" {
			items = append(items, listener.Port)
		}
	}
	return items
}
