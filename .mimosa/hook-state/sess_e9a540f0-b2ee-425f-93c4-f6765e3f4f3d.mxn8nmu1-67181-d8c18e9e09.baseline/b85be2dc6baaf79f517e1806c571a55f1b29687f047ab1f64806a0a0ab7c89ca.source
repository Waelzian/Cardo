package dockerapi

// 工作台返回结构。字段名与控制面 C# 契约一一对应（camelCase），
// 新增字段只追加，避免两端版本错位。

type ImageSummary struct {
	ID         string            `json:"id"`
	Tags       []string          `json:"tags"`
	Size       int64             `json:"size"`
	CreatedAt  int64             `json:"createdAt"`
	Labels     map[string]string `json:"labels"`
	Containers int64             `json:"containers"`
}

type ImageUsage struct {
	ID   string `json:"id"`
	Tag  string `json:"tag"`
	Size int64  `json:"size"`
}

type VolumeSummary struct {
	Name       string            `json:"name"`
	Driver     string            `json:"driver"`
	Mountpoint string            `json:"mountpoint"`
	CreatedAt  string            `json:"createdAt"`
	Labels     map[string]string `json:"labels"`
	RefCount   int               `json:"refCount"`
	UsedBy     []string          `json:"usedBy"`
}

type NetworkContainer struct {
	ID   string `json:"id"`
	Name string `json:"name"`
	IPv4 string `json:"ipv4"`
}

type NetworkSummary struct {
	ID         string             `json:"id"`
	Name       string             `json:"name"`
	Driver     string             `json:"driver"`
	Scope      string             `json:"scope"`
	Internal   bool               `json:"internal"`
	Subnet     string             `json:"subnet"`
	Gateway    string             `json:"gateway"`
	Containers []NetworkContainer `json:"containers"`
}

type PortBinding struct {
	ContainerPort int    `json:"containerPort"`
	HostPort      int    `json:"hostPort"`
	HostIp        string `json:"hostIp"`
	Protocol      string `json:"protocol"`
}

type MountDetail struct {
	Type        string `json:"type"`
	Source      string `json:"source"`
	Destination string `json:"destination"`
	ReadOnly    bool   `json:"readOnly"`
}

type ContainerListItem struct {
	ID      string            `json:"id"`
	Name    string            `json:"name"`
	Image   string            `json:"image"`
	Command string            `json:"command"`
	Created int64             `json:"created"`
	State   string            `json:"state"`
	Status  string            `json:"status"`
	Health  string            `json:"health"`
	Ports   []PortBinding     `json:"ports"`
	Labels  map[string]string `json:"labels"`
	Stack   string            `json:"stack"`
	Service string            `json:"service"`
}

type ContainerDetail struct {
	ID            string            `json:"id"`
	Name          string            `json:"name"`
	Image         string            `json:"image"`
	ImageID       string            `json:"imageId"`
	State         string            `json:"state"`
	Status        string            `json:"status"`
	Health        string            `json:"health"`
	RestartCount  int               `json:"restartCount"`
	CreatedAt     int64             `json:"createdAt"`
	StartedAt     int64             `json:"startedAt"`
	FinishedAt    int64             `json:"finishedAt"`
	ExitCode      int               `json:"exitCode"`
	Command       string            `json:"command"`
	Args          []string          `json:"args"`
	Entrypoint    []string          `json:"entrypoint"`
	WorkingDir    string            `json:"workingDir"`
	User          string            `json:"user"`
	Env           []string          `json:"env"`
	Labels        map[string]string `json:"labels"`
	Ports         []PortBinding     `json:"ports"`
	Mounts        []MountDetail     `json:"mounts"`
	Networks      []string          `json:"networks"`
	RestartPolicy string            `json:"restartPolicy"`
	NetworkMode   string            `json:"networkMode"`
	CPUQuota      int64             `json:"cpuQuota"`
	MemoryLimit   int64             `json:"memoryLimit"`
	LogPath       string            `json:"logPath"`
}

type ContainerStats struct {
	CPUPercent    float64 `json:"cpuPercent"`
	MemoryUsage   uint64  `json:"memoryUsage"`
	MemoryLimit   uint64  `json:"memoryLimit"`
	MemoryPercent float64 `json:"memoryPercent"`
	NetworkRx     uint64  `json:"networkRx"`
	NetworkTx     uint64  `json:"networkTx"`
	BlockRead     uint64  `json:"blockRead"`
	BlockWrite    uint64  `json:"blockWrite"`
	Pids          uint64  `json:"pids"`
	SampledAt     int64   `json:"sampledAt"`
}

type StackService struct {
	Name      string           `json:"name"`
	Image     string           `json:"image"`
	Container []StackContainer `json:"containers"`
}

type StackContainer struct {
	ID      string `json:"id"`
	Name    string `json:"name"`
	State   string `json:"state"`
	Health  string `json:"health"`
	Image   string `json:"image"`
	Service string `json:"service"`
}

type StackSummary struct {
	Name       string           `json:"name"`
	Services   []StackService   `json:"services"`
	Containers []StackContainer `json:"containers"`
	Running    int              `json:"running"`
	Total      int              `json:"total"`
}

// CreateImagePullRequest 拉取镜像；Registry 为私有仓库凭据，不落日志。
type CreateImagePullRequest struct {
	Reference string        `json:"reference"`
	Registry  *RegistryAuth `json:"registry"`
}

type RegistryAuth struct {
	ServerAddress string `json:"serverAddress"`
	Username      string `json:"username"`
	Password      string `json:"password"`
}

type CreateVolumeRequest struct {
	Name   string            `json:"name"`
	Driver string            `json:"driver"`
	Labels map[string]string `json:"labels"`
}

type CreateNetworkRequest struct {
	Name     string            `json:"name"`
	Driver   string            `json:"driver"`
	Subnet   string            `json:"subnet"`
	Gateway  string            `json:"gateway"`
	Internal bool              `json:"internal"`
	Labels   map[string]string `json:"labels"`
}

type StackDeployRequest struct {
	Yaml         string        `json:"yaml"`
	PurgeVolumes bool          `json:"purgeVolumes"`
	Registry     *RegistryAuth `json:"registry"`
}

type OperationResult struct {
	Message string   `json:"message"`
	Deleted []string `json:"deleted"`
}
