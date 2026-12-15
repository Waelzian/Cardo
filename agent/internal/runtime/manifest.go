package runtime

// Manifest 是代理心跳上报的能力清单 v2。schemaVersion=2 时控制面按
// runtimes[]/operations 过滤命令；v1 代理只上报 executors[]，由控制面兼容解析。
type Manifest struct {
	SchemaVersion  int             `json:"schemaVersion"`
	Agent          AgentInfo       `json:"agent"`
	Runtimes       []RuntimeInfo   `json:"runtimes"`
	Apisix         ApisixInfo      `json:"apisix"`
	Observed       Observed        `json:"observed"`
	ManagedPlugins []ManagedPlugin `json:"managedPlugins"`
	StreamProxy    StreamProxy     `json:"streamProxy"`
	ConfigHash     string          `json:"configHash,omitempty"`
}

type AgentInfo struct {
	Version string `json:"version"`
	OS      string `json:"os"`
	Arch    string `json:"arch"`
}

type EngineInfo struct {
	Name     string `json:"name"`
	Version  string `json:"version,omitempty"`
	Rootless bool   `json:"rootless"`
}

type ResourceInfo struct {
	Kind    string `json:"kind"`
	Ref     string `json:"ref"`
	Image   string `json:"image,omitempty"`
	Running bool   `json:"running"`
}

type PathsInfo struct {
	Home    string `json:"home,omitempty"`
	Config  string `json:"config,omitempty"`
	Plugins string `json:"plugins,omitempty"`
}

type WritableInfo struct {
	Config  bool `json:"config"`
	Plugins bool `json:"plugins"`
}

// StreamListenerRange 是实例声明的四层端口段（容器端口），闭区间。
type StreamListenerRange struct {
	Start int `json:"start"`
	End   int `json:"end"`
}

type Limits struct {
	StreamListenerRange []int `json:"streamListenerRange,omitempty"`
}

type RuntimeInfo struct {
	Kind       string       `json:"kind"`
	Available  bool         `json:"available"`
	ReasonCode *string      `json:"reasonCode"`
	Engine     EngineInfo   `json:"engine"`
	Resource   ResourceInfo `json:"resource"`
	Paths      PathsInfo    `json:"paths"`
	Writable   WritableInfo `json:"writable"`
	Operations []string     `json:"operations"`
	Limits     Limits       `json:"limits"`
}

type ApisixInfo struct {
	Version       string   `json:"version,omitempty"`
	HTTPPlugins   []string `json:"httpPlugins"`
	StreamPlugins []string `json:"streamPlugins"`
	StreamEnabled bool     `json:"streamEnabled"`
}

type PortMapping struct {
	ContainerPort int    `json:"containerPort"`
	HostIP        string `json:"hostIp"`
	HostPort      int    `json:"hostPort"`
	Protocol      string `json:"protocol"`
}

type ListenerSet struct {
	TCP []int `json:"tcp"`
	UDP []int `json:"udp"`
}

type Observed struct {
	ConfigHash   string        `json:"configHash,omitempty"`
	PortMappings []PortMapping `json:"portMappings"`
	Listeners    ListenerSet   `json:"listeners"`
}

type ManagedPlugin struct {
	Name      string   `json:"name"`
	Positions []string `json:"positions"`
}

type StreamProxy struct {
	TCP []any `json:"tcp"`
	UDP []any `json:"udp"`
}

// HasOperation 判断运行时是否声明支持某操作。
func (r RuntimeInfo) HasOperation(operation string) bool {
	for _, item := range r.Operations {
		if item == operation {
			return true
		}
	}
	return false
}

// FindAvailable 返回第一个可用且支持该操作的运行时。
func (m *Manifest) FindAvailable(operation string) *RuntimeInfo {
	if m == nil {
		return nil
	}

	for index := range m.Runtimes {
		if m.Runtimes[index].Available && m.Runtimes[index].HasOperation(operation) {
			return &m.Runtimes[index]
		}
	}
	return nil
}
