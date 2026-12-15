package containercli

import (
	"encoding/json"
	"fmt"
	"sort"
	"strconv"
	"strings"

	"cardo-agent/internal/api"
	"cardo-agent/internal/apisixtpl"
	"cardo-agent/internal/runtime"
)

type portBinding struct {
	HostIP   string `json:"HostIp"`
	HostPort string `json:"HostPort"`
}

type inspectResult struct {
	Image string `json:"Image"`
	State struct {
		Running bool `json:"Running"`
	} `json:"State"`
	Config struct {
		Env []string `json:"Env"`
	} `json:"Config"`
	HostConfig struct {
		Binds         []string                 `json:"Binds"`
		NetworkMode   string                   `json:"NetworkMode"`
		PortBindings  map[string][]portBinding `json:"PortBindings"`
		RestartPolicy struct {
			Name string `json:"Name"`
		} `json:"RestartPolicy"`
	} `json:"HostConfig"`
	NetworkSettings struct {
		Networks map[string]struct {
			IPAddress string `json:"IPAddress"`
		} `json:"Networks"`
	} `json:"NetworkSettings"`
}

type snapshot struct {
	inspect   *inspectResult
	config    []byte
	doc       *apisixtpl.Document
	ports     []runtime.PortMapping
	listeners []api.Listener
}

func (e *Executor) probe() (runtime.RuntimeInfo, *snapshot, error) {
	info := runtime.RuntimeInfo{
		Kind:       e.kind,
		Available:  true,
		Engine:     runtime.EngineInfo{Name: runtime.BinaryName(e.kind), Version: e.engineVersion()},
		Resource:   runtime.ResourceInfo{Kind: "container", Ref: e.opts.Container},
		Paths:      runtime.PathsInfo{Home: e.opts.ApisixHome, Config: e.opts.ConfigPath, Plugins: e.opts.PluginsRoot},
		Writable:   runtime.WritableInfo{},
		Operations: []string{},
		Limits:     runtime.Limits{},
	}
	if e.opts.StreamPortRangeStart > 0 && e.opts.StreamPortRangeEnd >= e.opts.StreamPortRangeStart {
		info.Limits.StreamListenerRange = []int{e.opts.StreamPortRangeStart, e.opts.StreamPortRangeEnd}
	}

	setReason := func(code, message string, details map[string]any) {
		info.ReasonCode = &code
		info.Engine = runtime.EngineInfo{Name: runtime.BinaryName(e.kind), Version: info.Engine.Version}
		_ = message
		_ = details
	}

	if _, err := e.output("info"); err != nil {
		info.Available = false
		setReason(runtime.Code(err), "容器引擎不可用。", nil)
		return info, nil, nil
	}

	inspected, err := e.inspect()
	if err != nil {
		setReason(inspectReason(err), "APISIX 容器不存在或不可检查。", map[string]any{"container": e.opts.Container})
		return info, nil, nil
	}

	info.Resource.Image = inspected.Image
	info.Resource.Running = inspected.State.Running
	snap := &snapshot{inspect: inspected}
	snap.ports = portMappings(inspected)

	if !inspected.State.Running {
		setReason("container_not_running", "APISIX 容器未运行。", map[string]any{"container": e.opts.Container})
		return info, snap, nil
	}

	configData, err := e.ReadConfig()
	if err != nil {
		setReason(runtime.Code(err), "读取 APISIX 配置失败。", nil)
		return info, snap, nil
	}

	doc, err := apisixtpl.Parse(configData)
	if err != nil {
		setReason("config_invalid", "APISIX 配置无法解析。", nil)
		return info, snap, nil
	}

	snap.config = configData
	snap.doc = doc
	snap.listeners = doc.StreamListeners()

	info.Writable.Config = e.writableFile(e.opts.ConfigPath)
	info.Writable.Plugins = e.writableDirectory(e.opts.PluginsRoot)
	info.Operations = operations(info.Writable)

	return info, snap, nil
}

func operations(writable runtime.WritableInfo) []string {
	operations := []string{
		runtime.OperationConfigRead,
		runtime.OperationPluginVerify,
		runtime.OperationReload,
		runtime.OperationRestart,
		runtime.OperationMetrics,
	}
	if writable.Plugins {
		operations = append(operations,
			runtime.OperationPluginInstall,
			runtime.OperationPluginRemove)
	}
	if writable.Config {
		operations = append(operations, runtime.OperationConfigWrite, runtime.OperationListeners)
	}
	sort.Strings(operations)
	return operations
}

// Manifest 构建能力清单 v2；观测字段来自当前容器的实际状态。
func (e *Executor) Manifest() (*runtime.Manifest, error) {
	info, snap, err := e.probe()
	if err != nil {
		return nil, err
	}

	manifest := &runtime.Manifest{
		SchemaVersion: 2,
		Agent: runtime.AgentInfo{
			Version: e.opts.AgentVersion,
			OS:      hostOS(),
			Arch:    hostArch(),
		},
		Runtimes:       append([]runtime.RuntimeInfo{info}, e.siblings...),
		Apisix:         runtime.ApisixInfo{HTTPPlugins: []string{}, StreamPlugins: []string{}},
		Observed:       runtime.Observed{PortMappings: []runtime.PortMapping{}, Listeners: runtime.ListenerSet{TCP: []int{}, UDP: []int{}}},
		ManagedPlugins: []runtime.ManagedPlugin{},
		StreamProxy:    runtime.StreamProxy{TCP: []any{}, UDP: []any{}},
	}

	if snap == nil {
		return manifest, nil
	}

	manifest.Observed.PortMappings = snap.ports
	if snap.doc != nil {
		httpPlugins, streamPlugins := snap.doc.PluginLists()
		manifest.Apisix.HTTPPlugins = httpPlugins
		manifest.Apisix.StreamPlugins = streamPlugins
		manifest.Apisix.StreamEnabled = len(streamPlugins) > 0 || len(snap.listeners) > 0
		manifest.ConfigHash = snap.doc.Hash()
		manifest.Observed.ConfigHash = manifest.ConfigHash
		manifest.Observed.Listeners.TCP, manifest.Observed.Listeners.UDP = listenerPorts(snap.listeners)
		manifest.StreamProxy.TCP = tcpItems(snap.listeners)
		manifest.StreamProxy.UDP = udpItems(snap.listeners)
		manifest.ManagedPlugins = e.managedPlugins()
	}

	if snap.inspect != nil && snap.inspect.State.Running {
		manifest.Apisix.Version = e.apisixVersion()
	}

	return manifest, nil
}

func (e *Executor) engineVersion() string {
	output, err := e.output("--version")
	if err != nil {
		return ""
	}
	fields := strings.Fields(strings.TrimSpace(output))
	if len(fields) == 0 {
		return ""
	}
	return fields[len(fields)-1]
}

func (e *Executor) apisixVersion() string {
	output, err := e.output("exec", e.opts.Container, "apisix", "version")
	if err != nil {
		return ""
	}
	fields := strings.Fields(strings.TrimSpace(output))
	if len(fields) >= 2 {
		return fields[len(fields)-1]
	}
	return strings.TrimSpace(output)
}

func (e *Executor) inspect() (*inspectResult, error) {
	output, err := e.output("inspect", e.opts.Container)
	if err != nil {
		return nil, err
	}

	var results []inspectResult
	if err := json.Unmarshal([]byte(output), &results); err != nil || len(results) == 0 {
		return nil, runtime.NewReason("container_missing", "容器信息不合法。", nil)
	}
	return &results[0], nil
}

func inspectReason(err error) string {
	message := strings.ToLower(err.Error())
	switch {
	case strings.Contains(message, "permission denied"):
		return "permission_denied"
	case strings.Contains(message, "no such") || strings.Contains(message, "not found") || strings.Contains(message, "does not exist"):
		return "container_missing"
	default:
		return "command_failed"
	}
}

func (e *Executor) writableFile(path string) bool {
	return e.exec("touch", path) == nil
}

func (e *Executor) writableDirectory(path string) bool {
	if err := e.exec("mkdir", "-p", path); err != nil {
		return false
	}
	marker := path + "/.cardo-write-test"
	if err := e.exec("touch", marker); err != nil {
		return false
	}
	_ = e.exec("rm", "-f", marker)
	return true
}

func (e *Executor) managedPlugins() []runtime.ManagedPlugin {
	var result []runtime.ManagedPlugin
	for _, position := range []struct {
		dir       string
		positions []string
	}{
		{e.pluginDir(false), []string{"route"}},
		{e.pluginDir(true), []string{"stream"}},
	} {
		output, err := e.output("exec", e.opts.Container, "ls", "-1", position.dir)
		if err != nil {
			continue
		}
		for _, line := range strings.Split(strings.TrimSpace(output), "\n") {
			name := strings.TrimSuffix(strings.TrimSpace(line), ".lua")
			if name == "" || strings.Contains(name, " ") {
				continue
			}
			if strings.HasSuffix(strings.TrimSpace(line), ".lua") {
				result = append(result, runtime.ManagedPlugin{Name: name, Positions: position.positions})
			}
		}
	}
	return result
}

func portMappings(info *inspectResult) []runtime.PortMapping {
	var mappings []runtime.PortMapping
	for key, bindings := range info.HostConfig.PortBindings {
		protocol := "tcp"
		if slash := strings.LastIndex(key, "/"); slash >= 0 {
			protocol = key[slash+1:]
			key = key[:slash]
		}

		containerStart, containerEnd := parseRange(key)
		if containerStart == 0 {
			continue
		}

		for _, binding := range bindings {
			hostStart, hostEnd := parseRange(binding.HostPort)
			if hostStart == 0 {
				hostStart, hostEnd = containerStart, containerEnd
			}

			for port := containerStart; port <= containerEnd; port++ {
				offset := port - containerStart
				hostPort := hostStart + offset
				if hostEnd-hostStart < containerEnd-containerStart {
					hostPort = hostStart
				}

				hostIP := binding.HostIP
				if hostIP == "" {
					hostIP = "0.0.0.0"
				}

				mappings = append(mappings, runtime.PortMapping{
					ContainerPort: port,
					HostIP:        hostIP,
					HostPort:      hostPort,
					Protocol:      protocol,
				})
			}
		}
	}

	sort.Slice(mappings, func(i, j int) bool {
		if mappings[i].ContainerPort != mappings[j].ContainerPort {
			return mappings[i].ContainerPort < mappings[j].ContainerPort
		}
		return mappings[i].Protocol < mappings[j].Protocol
	})
	return mappings
}

func parseRange(value string) (int, int) {
	value = strings.TrimSpace(value)
	if value == "" {
		return 0, 0
	}

	parts := strings.SplitN(value, "-", 2)
	start, err := strconv.Atoi(strings.TrimSpace(parts[0]))
	if err != nil {
		return 0, 0
	}
	end := start
	if len(parts) == 2 {
		if parsed, err := strconv.Atoi(strings.TrimSpace(parts[1])); err == nil {
			end = parsed
		}
	}
	if end < start {
		end = start
	}
	return start, end
}

// listenerMappings 返回容器端口到宿主地址的映射索引。
func listenerMappings(ports []runtime.PortMapping) map[string]runtime.PortMapping {
	result := make(map[string]runtime.PortMapping, len(ports))
	for _, mapping := range ports {
		result[fmt.Sprintf("%s/%d", mapping.Protocol, mapping.ContainerPort)] = mapping
	}
	return result
}

func dialAddress(mapping runtime.PortMapping) string {
	host := mapping.HostIP
	if host == "" || host == "0.0.0.0" || host == "::" {
		host = "127.0.0.1"
	}
	return fmt.Sprintf("%s:%d", host, mapping.HostPort)
}
