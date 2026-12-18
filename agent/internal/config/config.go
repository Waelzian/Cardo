package config

import (
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"runtime"
)

type Executor struct {
	Kind        string `json:"kind"`
	PodmanPath  string `json:"podmanPath,omitempty"`
	Binary      string `json:"binary,omitempty"`
	Container   string `json:"container"`
	ApisixHome  string `json:"apisixHome"`
	ConfigPath  string `json:"configPath"`
	PluginsRoot string `json:"pluginsRoot"`
	AdminURL    string `json:"adminUrl,omitempty"`
	MetricsURL  string `json:"metricsUrl,omitempty"`
	Reload      string `json:"reload,omitempty"`
	// 实例声明的四层端口段（容器端口），闭区间；0 表示未声明。
	StreamPortRangeStart int `json:"streamPortRangeStart,omitempty"`
	StreamPortRangeEnd   int `json:"streamPortRangeEnd,omitempty"`
}

const (
	RoleGateway = "gateway"
	RoleServer  = "server"
)

type Config struct {
	PanelURL         string `json:"panelUrl"`
	Role             string `json:"role,omitempty"`
	AgentID          string `json:"agentId,omitempty"`
	ServerID         string `json:"serverId,omitempty"`
	DeploymentID     string `json:"deploymentId,omitempty"`
	InstanceID       string `json:"instanceId,omitempty"`
	Name             string `json:"name"`
	CertPath         string `json:"certPath"`
	KeyPath          string `json:"keyPath"`
	CAPath           string `json:"caPath,omitempty"`
	ServerCertSHA256 string `json:"serverCertSha256"`
	HeartbeatSeconds int    `json:"heartbeatSeconds"`
	// 服务器角色的文件根目录白名单；为空时拒绝一切文件访问。
	FilesRoots []string `json:"filesRoots,omitempty"`
	// 服务器角色的 Docker Engine API 地址；为空时使用 DOCKER_HOST 或平台默认 socket。
	DockerHost string `json:"dockerHost,omitempty"`
	// 应用文件受控根目录；必须与 daemon 可见路径一致（Agent 在容器内运行时需挂同一主机目录）。
	AppDataRoot string   `json:"appDataRoot,omitempty"`
	Executor    Executor `json:"executor"`
}

func (c *Config) IsServer() bool {
	return c.Role == RoleServer
}

func DefaultDir() (string, error) {
	if runtime.GOOS == "windows" {
		base := os.Getenv("LOCALAPPDATA")
		if base == "" {
			return "", fmt.Errorf("LOCALAPPDATA 未设置")
		}
		return filepath.Join(base, "Cardo", "Agent"), nil
	}

	home, err := os.UserHomeDir()
	if err != nil {
		return "", err
	}
	return filepath.Join(home, ".cardo-agent"), nil
}

func Path(dir string) string { return filepath.Join(dir, "agent.json") }

func Load(path string) (*Config, error) {
	data, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	var cfg Config
	if err := json.Unmarshal(data, &cfg); err != nil {
		return nil, err
	}
	if cfg.Role == "" {
		cfg.Role = RoleGateway
	}
	if cfg.HeartbeatSeconds <= 0 {
		cfg.HeartbeatSeconds = 15
	}

	if raw := os.Getenv("CARDO_FILES_ROOTS"); raw != "" {
		cfg.FilesRoots = filepath.SplitList(raw)
	}

	if raw := os.Getenv("CARDO_DOCKER_HOST"); raw != "" {
		cfg.DockerHost = raw
	}

	if raw := os.Getenv("CARDO_APP_DATA_ROOT"); raw != "" {
		cfg.AppDataRoot = raw
	}

	if cfg.IsServer() && cfg.AppDataRoot == "" {
		if runtime.GOOS == "windows" {
			base := os.Getenv("ProgramData")
			if base == "" {
				base = filepath.Join(os.Getenv("SystemDrive")+`\`, "ProgramData")
			}
			cfg.AppDataRoot = filepath.Join(base, "Cardo", "apps")
		} else {
			cfg.AppDataRoot = "/var/lib/cardo/apps"
		}
	}

	if cfg.IsServer() {
		return &cfg, nil
	}
	if cfg.Executor.Kind == "" {
		cfg.Executor.Kind = "podman"
	}
	if cfg.Executor.Container == "" {
		cfg.Executor.Container = "cardo-apisix"
	}
	if cfg.Executor.ApisixHome == "" {
		cfg.Executor.ApisixHome = "/usr/local/apisix"
	}
	if cfg.Executor.ConfigPath == "" {
		cfg.Executor.ConfigPath = cfg.Executor.ApisixHome + "/conf/config.yaml"
	}
	if cfg.Executor.PluginsRoot == "" {
		cfg.Executor.PluginsRoot = cfg.Executor.ApisixHome + "/cardo/plugins"
	}
	if raw := os.Getenv("CARDO_APISIX_ADMIN_URL"); raw != "" {
		cfg.Executor.AdminURL = raw
	}
	if cfg.Executor.AdminURL == "" {
		cfg.Executor.AdminURL = "http://127.0.0.1:9180"
	}
	if raw := os.Getenv("CARDO_APISIX_METRICS_URL"); raw != "" {
		cfg.Executor.MetricsURL = raw
	}
	if cfg.Executor.MetricsURL == "" {
		cfg.Executor.MetricsURL = "http://127.0.0.1:9091"
	}
	return &cfg, nil
}

func (c *Config) Save(path string) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		return err
	}
	data, err := json.MarshalIndent(c, "", "  ")
	if err != nil {
		return err
	}
	return os.WriteFile(path, append(data, '\n'), 0o600)
}
