package containercli

import (
	"fmt"
	"net"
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

func (e *Executor) ApplyStreamProfile(listeners []api.Listener) ([]api.Step, error) {
	var steps []api.Step
	if !e.writableFile(e.opts.ConfigPath) {
		return steps, runtime.NewReason(
			"config_read_only",
			"配置目录只读，无法应用四层监听。",
			map[string]any{"path": e.opts.ConfigPath})
	}

	if err := e.backupConfig(); err != nil {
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

	if err := e.WriteConfig(doc); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "install", Status: "succeeded"})

	if err := e.reload(); err != nil {
		_ = e.restoreLatestConfig()
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})

	if err := e.verifyListeners(listeners); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "verify", Status: "succeeded"})
	return steps, nil
}

func (e *Executor) RollbackStreamProfile() ([]api.Step, error) {
	var steps []api.Step
	if err := e.restoreLatestConfig(); err != nil {
		return steps, err
	}
	if err := e.reload(); err != nil {
		return steps, err
	}
	return append(steps, api.Step{Stage: "rollback", Status: "succeeded"}), nil
}

func (e *Executor) Reload() ([]api.Step, error) {
	if err := e.reload(); err != nil {
		return nil, err
	}
	return []api.Step{{Stage: "reload", Status: "succeeded"}}, nil
}

func (e *Executor) Restart() ([]api.Step, error) {
	if err := e.restart(); err != nil {
		return nil, err
	}
	return []api.Step{{Stage: "restart", Status: "succeeded"}}, nil
}

func (e *Executor) verifyListeners(listeners []api.Listener) error {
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

		if err := waitReachable(protocol, dialAddress(mapping)); err != nil {
			return runtime.NewReason(
				"listener_unreachable",
				"监听端口在宿主不可连通。",
				map[string]any{"address": dialAddress(mapping), "reason": err.Error()})
		}
	}
	return nil
}

func waitReachable(protocol, address string) error {
	var lastErr error
	for attempt := 0; attempt < 10; attempt++ {
		conn, err := net.DialTimeout(mapProtocol(protocol), address, time.Second)
		if err == nil {
			_ = conn.Close()
			return nil
		}
		lastErr = err
		time.Sleep(500 * time.Millisecond)
	}
	return lastErr
}

func mapProtocol(protocol string) string {
	if protocol == "udp" {
		return "udp"
	}
	return "tcp"
}

func (e *Executor) restart() error {
	if err := e.run("restart", e.opts.Container); err != nil {
		return err
	}
	return e.waitRunning()
}

func (e *Executor) reload() error {
	if err := e.exec("apisix", "reload"); err == nil {
		return nil
	}
	return e.restart()
}

func (e *Executor) waitRunning() error {
	deadline := time.Now().Add(30 * time.Second)
	for time.Now().Before(deadline) {
		info, err := e.inspect()
		if err == nil && info.State.Running {
			return nil
		}
		time.Sleep(time.Second)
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
