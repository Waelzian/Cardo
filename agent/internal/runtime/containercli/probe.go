package containercli

import (
	"sort"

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
		Binds          []string                 `json:"Binds"`
		NetworkMode    string                   `json:"NetworkMode"`
		PortBindings   map[string][]portBinding `json:"PortBindings"`
		ReadonlyRootfs bool                     `json:"ReadonlyRootfs"`
		RestartPolicy  struct {
			Name string `json:"Name"`
		} `json:"RestartPolicy"`
	} `json:"HostConfig"`
	Mounts []struct {
		Destination string `json:"Destination"`
		RW          bool   `json:"RW"`
	} `json:"Mounts"`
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
