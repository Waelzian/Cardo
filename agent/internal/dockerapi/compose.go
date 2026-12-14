package dockerapi

import (
	"fmt"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"

	"gopkg.in/yaml.v3"
)

// Compose Stack 由本包按项目标签管理：不调用 docker compose CLI，
// 逐服务翻译成本包已有的容器/网络/卷原语，因此 Portainer 之外也能在控制面统一查看。

var stackNamePattern = regexp.MustCompile(`^[a-z0-9][a-z0-9_-]{0,62}$`)

type composeFile struct {
	Services map[string]composeService `yaml:"services"`
	Volumes  map[string]any            `yaml:"volumes"`
	Networks map[string]any            `yaml:"networks"`
}

type composeService struct {
	Image         string              `yaml:"image"`
	ContainerName string              `yaml:"container_name"`
	Command       stringList          `yaml:"command"`
	Entrypoint    stringList          `yaml:"entrypoint"`
	Environment   stringMap           `yaml:"environment"`
	Ports         []string            `yaml:"ports"`
	Volumes       []string            `yaml:"volumes"`
	Restart       string              `yaml:"restart"`
	WorkingDir    string              `yaml:"working_dir"`
	User          string              `yaml:"user"`
	Labels        stringMap           `yaml:"labels"`
	Healthcheck   *composeHealthCheck `yaml:"healthcheck"`
	Deploy        *composeDeploy      `yaml:"deploy"`
}

type composeHealthCheck struct {
	Test        stringList `yaml:"test"`
	Interval    string     `yaml:"interval"`
	Timeout     string     `yaml:"timeout"`
	Retries     int        `yaml:"retries"`
	StartPeriod string     `yaml:"start_period"`
	Disable     bool       `yaml:"disable"`
}

type composeDeploy struct {
	Resources *composeResources `yaml:"resources"`
}

type composeResources struct {
	Limits *composeLimits `yaml:"limits"`
}

type composeLimits struct {
	Cpus   string `yaml:"cpus"`
	Memory string `yaml:"memory"`
}

// stringList 接受 YAML 字符串或列表；字符串按空白切分。
type stringList []string

func (s *stringList) UnmarshalYAML(node *yaml.Node) error {
	switch node.Kind {
	case yaml.ScalarNode:
		var value string
		if err := node.Decode(&value); err != nil {
			return err
		}
		if trimmed := strings.TrimSpace(value); trimmed != "" {
			*s = strings.Fields(trimmed)
		}
		return nil
	case yaml.SequenceNode:
		var values []string
		if err := node.Decode(&values); err != nil {
			return err
		}
		*s = values
		return nil
	default:
		return fmt.Errorf("不支持的列表写法")
	}
}

// stringMap 接受 YAML 映射或 "KEY=VALUE" 列表。
type stringMap map[string]string

func (m *stringMap) UnmarshalYAML(node *yaml.Node) error {
	result := map[string]string{}

	switch node.Kind {
	case yaml.MappingNode:
		var values map[string]any
		if err := node.Decode(&values); err != nil {
			return err
		}
		for key, value := range values {
			result[key] = fmt.Sprint(value)
		}
	case yaml.SequenceNode:
		var entries []string
		if err := node.Decode(&entries); err != nil {
			return err
		}
		for _, entry := range entries {
			key, value, found := strings.Cut(entry, "=")
			if !found {
				result[strings.TrimSpace(entry)] = ""
				continue
			}
			result[strings.TrimSpace(key)] = value
		}
	case yaml.ScalarNode:
		var value string
		if err := node.Decode(&value); err != nil {
			return err
		}
		_ = value
	default:
		return fmt.Errorf("不支持的环境变量写法")
	}

	*m = result
	return nil
}

// ValidateCompose 只做静态校验并返回警告；错误阻断部署。
func ValidateCompose(yamlText string) ([]string, error) {
	file, err := parseCompose(yamlText)
	if err != nil {
		return nil, err
	}

	warnings := make([]string, 0, 4)
	for name, service := range file.Services {
		if service.ContainerName != "" {
			warnings = append(warnings, fmt.Sprintf("%s: container_name 会被项目命名覆盖", name))
		}
		if service.Deploy != nil {
			warnings = append(warnings, fmt.Sprintf("%s: 仅应用 deploy.resources 限制，其余编排字段忽略", name))
		}
	}

	return warnings, nil
}

func parseCompose(yamlText string) (*composeFile, error) {
	if strings.TrimSpace(yamlText) == "" {
		return nil, fmt.Errorf("invalid_request: Compose 内容为空")
	}

	var file composeFile
	if err := yaml.Unmarshal([]byte(yamlText), &file); err != nil {
		return nil, fmt.Errorf("compose_invalid: %w", err)
	}

	if len(file.Services) == 0 {
		return nil, fmt.Errorf("compose_invalid: 缺少 services")
	}

	for name, service := range file.Services {
		if strings.TrimSpace(service.Image) == "" {
			return nil, fmt.Errorf("compose_invalid: 服务 %s 缺少 image", name)
		}
	}

	return &file, nil
}

// DeployStack 校验并落地 Stack；同名项目的旧容器先停止删除。

func volumePrefix(stack, volume string) string {
	return "cardo-stack-" + stack + "-" + volume
}

func parseComposePorts(entries []string) ([]Port, error) {
	ports := make([]Port, 0, len(entries))

	for _, entry := range entries {
		value := strings.TrimSpace(entry)
		if value == "" {
			continue
		}

		protocol := "tcp"
		if base, suffix, found := strings.Cut(value, "/"); found {
			value = base
			protocol = strings.ToLower(suffix)
		}

		parts := strings.Split(value, ":")
		switch len(parts) {
		case 1:
			containerPort, err := strconv.Atoi(parts[0])
			if err != nil {
				return nil, fmt.Errorf("端口 %q 不合法", entry)
			}
			ports = append(ports, Port{ContainerPort: containerPort, Protocol: protocol})
		default:
			hostPort, err := strconv.Atoi(parts[len(parts)-2])
			if err != nil {
				return nil, fmt.Errorf("端口 %q 不合法", entry)
			}
			containerPort, err := strconv.Atoi(parts[len(parts)-1])
			if err != nil {
				return nil, fmt.Errorf("端口 %q 不合法", entry)
			}
			ports = append(ports, Port{HostPort: hostPort, ContainerPort: containerPort, Protocol: protocol})
		}
	}

	return ports, nil
}

func parseComposeVolumes(stack string, entries []string) ([]Mount, []Mount, error) {
	volumes := make([]Mount, 0, len(entries))
	binds := make([]Mount, 0, len(entries))

	for _, entry := range entries {
		value := strings.TrimSpace(entry)
		if value == "" {
			continue
		}

		parts := strings.Split(value, ":")
		if len(parts) < 2 {
			// 匿名卷：只声明容器路径。
			volumes = append(volumes, Mount{
				Volume:        volumePrefix(stack, "anon-"+sanitizeVolume(parts[0])),
				ContainerPath: parts[0],
			})
			continue
		}

		source := parts[0]
		target := parts[1]
		readOnly := len(parts) > 2 && strings.Contains(parts[2], "ro")

		if strings.HasPrefix(source, "/") || filepath.IsAbs(source) {
			binds = append(binds, Mount{BindSource: source, ContainerPath: target, ReadOnly: readOnly})
			continue
		}

		volumes = append(volumes, Mount{Volume: volumePrefix(stack, source), ContainerPath: target, ReadOnly: readOnly})
	}

	return volumes, binds, nil
}

func sanitizeVolume(value string) string {
	var builder strings.Builder
	for _, char := range value {
		if (char >= 'a' && char <= 'z') || (char >= 'A' && char <= 'Z') || (char >= '0' && char <= '9') || char == '-' || char == '_' {
			builder.WriteRune(char)
		} else {
			builder.WriteRune('-')
		}
	}
	result := strings.Trim(builder.String(), "-")
	if result == "" {
		return "data"
	}
	return result
}
