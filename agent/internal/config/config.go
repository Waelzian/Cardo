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
	Container   string `json:"container"`
	ApisixHome  string `json:"apisixHome"`
	ConfigPath  string `json:"configPath"`
	PluginsRoot string `json:"pluginsRoot"`
	Reload      string `json:"reload,omitempty"`
}

const (
	RoleGateway = "gateway"
	RoleServer  = "server"
)

type Config struct {
	PanelURL         string   `json:"panelUrl"`
	Role             string   `json:"role,omitempty"`
	AgentID          string   `json:"agentId,omitempty"`
	ServerID         string   `json:"serverId,omitempty"`
	DeploymentID     string   `json:"deploymentId,omitempty"`
	Name             string   `json:"name"`
	CertPath         string   `json:"certPath"`
	KeyPath          string   `json:"keyPath"`
	CAPath           string   `json:"caPath,omitempty"`
	ServerCertSHA256 string   `json:"serverCertSha256"`
	HeartbeatSeconds int      `json:"heartbeatSeconds"`
	Executor         Executor `json:"executor"`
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
