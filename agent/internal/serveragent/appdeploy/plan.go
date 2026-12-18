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
	Artifacts     []Artifact        `json:"artifacts"`
	Command       string            `json:"command"`
	Args          []string          `json:"args"`
	WorkingDir    string            `json:"workingDir"`
	User          string            `json:"user"`
	Env           map[string]string `json:"env"`
	Ports         []Port            `json:"ports"`
	Files         []ProcessFile     `json:"files"`
	RestartPolicy string            `json:"restartPolicy"`

	EnableOnBoot        bool     `json:"enableOnBoot"`
	KillSignal          string   `json:"killSignal"`
	TimeoutStopSeconds  int      `json:"timeoutStopSeconds"`
	RestartDelaySeconds int      `json:"restartDelaySeconds"`
	After               []string `json:"after"`
	Requires            []string `json:"requires"`
	ExecReload          string   `json:"execReload"`
	CPUQuota            string   `json:"cpuQuota"`
	MemoryMax           string   `json:"memoryMax"`
	MemoryHigh          string   `json:"memoryHigh"`
	TasksMax            *int     `json:"tasksMax"`
	LimitNOFILE         *int     `json:"limitNOFILE"`
	NoNewPrivileges     bool     `json:"noNewPrivileges"`
	ProtectSystem       string   `json:"protectSystem"`
	ReadWritePaths      []string `json:"readWritePaths"`
	DataDirs            []string `json:"dataDirs"`
	LogMode             string   `json:"logMode"`
	LogMaxSizeMB        int      `json:"logMaxSizeMB"`
	LogMaxFiles         int      `json:"logMaxFiles"`

	HealthCheck *HealthCheck      `json:"healthCheck"`
	Labels      map[string]string `json:"labels"`
}

// Artifact 是按 CPU 架构选择的制品包。
type Artifact struct {
	Arch   string `json:"arch"`
	URL    string `json:"url"`
	Sha256 string `json:"sha256"`
}

type ProcessFile struct {
	Path    string `json:"path"`
	Content string `json:"content"`
	Mode    int    `json:"mode"`
}

type Container struct {
	Name           string            `json:"name"`
	Alias          string            `json:"alias"`
	SharedAlias    string            `json:"sharedAlias"`
	Image          string            `json:"image"`
	Registry       *Registry         `json:"registry"`
	Command        []string          `json:"command"`
	Args           []string          `json:"args"`
	Env            map[string]string `json:"env"`
	Ports          []Port            `json:"ports"`
	Mounts         []Mount           `json:"mounts"`
	Binds          []Bind            `json:"binds"`
	Files          []File            `json:"files"`
	Resources      *Resources        `json:"resources"`
	PidsLimit      *int64            `json:"pidsLimit,omitempty"`
	LogMaxSize     string            `json:"logMaxSize,omitempty"`
	LogMaxFile     string            `json:"logMaxFile,omitempty"`
	RestartPolicy  string            `json:"restartPolicy"`
	NetworkMode    string            `json:"networkMode"`
	Networks       []string          `json:"networks"`
	ExtraHosts     []string          `json:"extraHosts"`
	ShmSizeBytes   *int64            `json:"shmSizeBytes"`
	Ulimits        []Ulimit          `json:"ulimits"`
	ReadOnlyRootfs bool              `json:"readOnlyRootfs"`
	PostStart      []string          `json:"postStart"`
	PreStop        []string          `json:"preStop"`
	HealthCheck    *HealthCheck      `json:"healthCheck"`
	Labels         map[string]string `json:"labels"`
}

type Registry struct {
	Server   string `json:"server"`
	Username string `json:"username"`
	Password string `json:"password"`
}

type Bind struct {
	Source        string `json:"source"`
	ContainerPath string `json:"containerPath"`
	ReadOnly      bool   `json:"readOnly"`
}

type Ulimit struct {
	Name string `json:"name"`
	Soft int64  `json:"soft"`
	Hard int64  `json:"hard"`
}

type Port struct {
	Name          string `json:"name"`
	ContainerPort int    `json:"containerPort"`
	HostPort      int    `json:"hostPort"`
	HostIP        string `json:"hostIp,omitempty"`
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
	Writable      bool   `json:"writable"`
}

type Resources struct {
	Cpus        *float64 `json:"cpus"`
	MemoryBytes *int64   `json:"memoryBytes"`
}

// HealthCheck 支持 command / http / tcp；容器运行时按镜像内视角执行。
type HealthCheck struct {
	Type               string   `json:"type"`
	Command            []string `json:"command"`
	URL                string   `json:"url"`
	Port               int      `json:"port"`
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
