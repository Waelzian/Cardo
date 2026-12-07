package appdeploy

import (
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
)

const processRuntime = "process"

// deploymentMeta 记录本机部署的运行时与组件，供 start/stop/remove/inspect 与日志路由使用。
type deploymentMeta struct {
	DeploymentID string        `json:"deploymentId"`
	RevisionID   string        `json:"revisionId"`
	Runtime      string        `json:"runtime"`
	Processes    []processMeta `json:"processes"`
}

type processMeta struct {
	Name          string       `json:"name"`
	Alias         string       `json:"alias"`
	Unit          string       `json:"unit"`
	Exe           string       `json:"exe"`
	Args          []string     `json:"args"`
	WorkingDir    string       `json:"workingDir"`
	User          string       `json:"user"`
	EnvFile       string       `json:"envFile"`
	LogDir        string       `json:"logDir"`
	RestartPolicy string       `json:"restartPolicy"`
	HealthCheck   *HealthCheck `json:"healthCheck"`
}

func metaFile(dataRoot, deploymentID string) string {
	return filepath.Join(dataRoot, deploymentID, "meta.json")
}

func loadMeta(dataRoot, deploymentID string) (*deploymentMeta, error) {
	if dataRoot == "" || deploymentID == "" {
		return nil, fmt.Errorf("meta_invalid: 缺少部署标识")
	}

	data, err := os.ReadFile(metaFile(dataRoot, deploymentID))
	if err != nil {
		return nil, err
	}

	var meta deploymentMeta
	if err := json.Unmarshal(data, &meta); err != nil {
		return nil, fmt.Errorf("meta_invalid: %w", err)
	}

	return &meta, nil
}

func saveMeta(dataRoot string, meta *deploymentMeta) error {
	path := metaFile(dataRoot, meta.DeploymentID)
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return fmt.Errorf("创建元数据目录失败: %w", err)
	}

	data, err := json.MarshalIndent(meta, "", "  ")
	if err != nil {
		return fmt.Errorf("序列化元数据失败: %w", err)
	}

	temp := path + ".tmp"
	if err := os.WriteFile(temp, append(data, '\n'), 0o600); err != nil {
		return fmt.Errorf("写入元数据失败: %w", err)
	}

	if err := os.Rename(temp, path); err != nil {
		_ = os.Remove(temp)
		return fmt.Errorf("保存元数据失败: %w", err)
	}

	return nil
}

// findProcessByUnit 反查进程所属部署；日志读取用。
func findProcessByUnit(dataRoot, unit string) (*deploymentMeta, *processMeta) {
	entries, err := os.ReadDir(dataRoot)
	if err != nil {
		return nil, nil
	}

	for _, entry := range entries {
		if !entry.IsDir() {
			continue
		}

		meta, err := loadMeta(dataRoot, entry.Name())
		if err != nil || meta.Runtime != processRuntime {
			continue
		}

		for index := range meta.Processes {
			if meta.Processes[index].Unit == unit || meta.Processes[index].Name == unit {
				return meta, &meta.Processes[index]
			}
		}
	}

	return nil, nil
}
