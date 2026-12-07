package appdeploy

// Plan 是控制面下发的运行时计划（cardo.dev/plan/v1）。agent 不记录计划原文。
type Plan struct {
	ApiVersion     string      `json:"apiVersion"`
	DeploymentID   string      `json:"deploymentId"`
	RevisionID     string      `json:"revisionId"`
	RevisionNumber int         `json:"revisionNumber"`
	Action         string      `json:"action"`
	Runtime        string      `json:"runtime"`
	Network        string      `json:"network"`
	Containers     []Container `json:"containers"`
	Processes      []Process   `json:"processes"`
	Hooks          Hooks       `json:"hooks"`
}

// Process 是原生程序组件；Unit 为 systemd unit 名或 Windows 服务名。
type Process struct {
	Name          string            `json:"name"`
	Alias         string            `json:"alias"`
	Unit          string            `json:"unit"`
	ArtifactURL   string            `json:"artifactUrl"`
	Sha256        string            `json:"sha256"`
	Command       string            `json:"command"`
	Args          []string          `json:"args"`
	WorkingDir    string            `json:"workingDir"`
	User          string            `json:"user"`
	Env           map[string]string `json:"env"`
	Ports         []Port            `json:"ports"`
	Files         []ProcessFile     `json:"files"`
	RestartPolicy string            `json:"restartPolicy"`
	HealthCheck   *HealthCheck      `json:"healthCheck"`
	Labels        map[string]string `json:"labels"`
}

type ProcessFile struct {
	Path    string `json:"path"`
	Content string `json:"content"`
	Mode    int    `json:"mode"`
}

type Container struct {
	Name        string            `json:"name"`
	Alias       string            `json:"alias"`
	SharedAlias string            `json:"sharedAlias"`
	Image       string            `json:"image"`
	Command     []string          `json:"command"`
	Args        []string          `json:"args"`
	Env         map[string]string `json:"env"`
	Ports       []Port            `json:"ports"`
	Mounts      []Mount           `json:"mounts"`
	Files       []File            `json:"files"`
	Resources   *Resources        `json:"resources"`
	HealthCheck *HealthCheck      `json:"healthCheck"`
	Labels      map[string]string `json:"labels"`
}

type Port struct {
	Name          string `json:"name"`
	ContainerPort int    `json:"containerPort"`
	HostPort      int    `json:"hostPort"`
	Protocol      string `json:"protocol"`
}

type Mount struct {
	Volume        string `json:"volume"`
	ContainerPath string `json:"containerPath"`
	ReadOnly      bool   `json:"readOnly"`
}

type File struct {
	ContainerPath string `json:"containerPath"`
	Content       string `json:"content"`
	Mode          int    `json:"mode"`
}

type Resources struct {
	Cpus        *float64 `json:"cpus"`
	MemoryBytes *int64   `json:"memoryBytes"`
}

type HealthCheck struct {
	Command            []string `json:"command"`
	IntervalSeconds    int      `json:"intervalSeconds"`
	TimeoutSeconds     int      `json:"timeoutSeconds"`
	Retries            int      `json:"retries"`
	StartPeriodSeconds int      `json:"startPeriodSeconds"`
}

type Hooks struct {
	PostStart []string `json:"postStart"`
	PreStop   []string `json:"preStop"`
}

type Step struct {
	Sequence    int
	Phase       string
	Status      string
	Message     string
	StartedAt   int64
	CompletedAt int64
}

type Result struct {
	Containers []ContainerState
	Steps      []Step
}

type ContainerState struct {
	Name      string
	ID        string
	State     string
	Health    string
	Image     string
	StartedAt int64
}
