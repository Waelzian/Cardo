package serveragent

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"os/exec"
	"runtime"
	"strconv"
	"strings"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

// serviceEntry 是跨平台归一化的系统服务。
type serviceEntry struct {
	Name        string
	DisplayName string
	Status      string
	Description string
}

// serviceDetailEntry 是单个 unit 的运行态与开机自启信息。
type serviceDetailEntry struct {
	Name          string
	Description   string
	ActiveState   string
	SubState      string
	UnitFileState string
	MainPID       int32
	MemoryBytes   uint64
	Fragment      string
}

// processEntry 是一条进程快照，监听端口复用同一采集时刻。
type processEntry struct {
	PID         int32
	ParentPID   int32
	Name        string
	User        string
	CPUPercent  float64
	MemoryBytes uint64
	Command     string
	State       string
}

type listenPortEntry struct {
	Protocol    string
	Address     string
	Port        int32
	State       string
	PID         int32
	ProcessName string
}

// containerEntry 是跨平台归一化的容器。
type containerEntry struct {
	ID        string
	Name      string
	Image     string
	State     string
	Status    string
	CreatedAt string
	Labels    map[string]string
	Ports     []containerPortEntry
}

type containerPortEntry struct {
	ContainerPort int32
	HostPort      int32
	Protocol      string
}

// collectInventory 汇总系统服务与容器；任一来源失败不影响另一来源。
func (r *Runner) collectInventory(ctx context.Context) *agentv1.InventorySnapshot {
	snapshot := &agentv1.InventorySnapshot{CollectedAtUnix: time.Now().Unix()}
	var problems []string

	services, servicesTruncated, err := listServices(ctx)
	if err != nil {
		problems = append(problems, "服务列表: "+err.Error())
	}
	for _, service := range services {
		snapshot.Services = append(snapshot.Services, &agentv1.ServiceInfo{
			Name:        service.Name,
			DisplayName: service.DisplayName,
			Status:      service.Status,
			Description: service.Description,
		})
	}

	containers, containersTruncated, err := r.listContainers(ctx)
	if err != nil {
		problems = append(problems, "容器列表: "+err.Error())
	}
	for _, container := range containers {
		info := &agentv1.ContainerInfo{
			Id:        container.ID,
			Name:      container.Name,
			Image:     container.Image,
			State:     container.State,
			Status:    container.Status,
			CreatedAt: container.CreatedAt,
			Labels:    container.Labels,
		}
		for _, port := range container.Ports {
			info.Ports = append(info.Ports, &agentv1.ContainerPortInfo{
				ContainerPort: port.ContainerPort,
				HostPort:      port.HostPort,
				Protocol:      port.Protocol,
			})
		}
		snapshot.Containers = append(snapshot.Containers, info)
	}

	snapshot.Truncated = servicesTruncated || containersTruncated
	snapshot.Error = strings.Join(problems, "; ")
	return snapshot
}

// containerCLI 优先使用 podman，其次 docker；只按可执行文件查找，不经过 Shell。
func containerCLI() (string, error) {
	for _, name := range []string{"podman", "docker"} {
		if path, err := exec.LookPath(name); err == nil {
			return path, nil
		}
	}

	return "", fmt.Errorf("未找到 podman 或 docker")
}

// listContainers 优先走 Docker Engine API（含 labels/ports），失败时回退 CLI；
// Windows 仍不支持容器管理。
func (r *Runner) listContainers(ctx context.Context) ([]containerEntry, bool, error) {
	if runtime.GOOS == "windows" {
		return nil, false, fmt.Errorf("not_supported: Windows 不支持容器管理")
	}

	if client, err := r.ensureDocker(ctx); err == nil {
		items, listErr := client.ListAll(ctx)
		if listErr == nil {
			truncated := len(items) > 300
			result := make([]containerEntry, 0, min(len(items), 300))
			for _, item := range items {
				if len(result) >= 300 {
					break
				}

				entry := containerEntry{
					ID:     item.ID,
					Name:   item.Name,
					Image:  item.Image,
					State:  normalizeContainerState(item.State),
					Status: item.State,
					Labels: item.Labels,
				}
				for _, port := range item.Ports {
					entry.Ports = append(entry.Ports, containerPortEntry{
						ContainerPort: int32(port.ContainerPort),
						HostPort:      int32(port.HostPort),
						Protocol:      port.Protocol,
					})
				}
				result = append(result, entry)
			}

			return result, truncated, nil
		}
	}

	return listContainersCLI(ctx)
}

func listContainersCLI(ctx context.Context) ([]containerEntry, bool, error) {
	if runtime.GOOS == "windows" {
		return nil, false, fmt.Errorf("not_supported: Windows 不支持容器管理")
	}

	cli, err := containerCLI()
	if err != nil {
		return nil, false, err
	}

	cmd := exec.CommandContext(ctx, cli, "ps", "-a", "--format", "json")
	var stderr bytes.Buffer
	cmd.Stderr = &stderr

	output, err := cmd.Output()
	if err != nil {
		return nil, false, fmt.Errorf("%s ps 失败: %v %s", cli, err, strings.TrimSpace(stderr.String()))
	}

	records, err := parseContainerRecords(output)
	if err != nil {
		return nil, false, err
	}

	truncated := len(records) > 300
	result := make([]containerEntry, 0, min(len(records), 300))
	for _, record := range records {
		if len(result) >= 300 {
			break
		}

		state := normalizeContainerState(pick(record, "State"))
		result = append(result, containerEntry{
			ID:        pick(record, "Id", "ID"),
			Name:      normalizeName(record["Names"]),
			Image:     pick(record, "Image"),
			State:     state,
			Status:    pick(record, "Status"),
			CreatedAt: pick(record, "CreatedAt", "Created"),
		})
	}

	return result, truncated, nil
}

func normalizeContainerState(state string) string {
	switch strings.ToLower(strings.TrimSpace(state)) {
	case "running":
		return "running"
	case "exited", "stopped", "dead":
		return "stopped"
	case "failed":
		return "failed"
	default:
		return "unknown"
	}
}

// parseContainerRecords 同时兼容 podman 的 JSON 数组与 docker 的逐行 JSON。
func parseContainerRecords(output []byte) ([]map[string]any, error) {
	trimmed := bytes.TrimSpace(output)
	if len(trimmed) == 0 {
		return nil, nil
	}

	if trimmed[0] == '[' {
		var records []map[string]any
		if err := json.Unmarshal(trimmed, &records); err != nil {
			return nil, fmt.Errorf("解析容器列表失败: %w", err)
		}
		return records, nil
	}

	records := make([]map[string]any, 0, 16)
	for _, line := range bytes.Split(trimmed, []byte("\n")) {
		line = bytes.TrimSpace(line)
		if len(line) == 0 {
			continue
		}

		var record map[string]any
		if err := json.Unmarshal(line, &record); err != nil {
			return nil, fmt.Errorf("解析容器行失败: %w", err)
		}
		records = append(records, record)
	}

	return records, nil
}

func normalizeName(value any) string {
	switch typed := value.(type) {
	case string:
		return typed
	case []any:
		if len(typed) > 0 {
			return fmt.Sprint(typed[0])
		}
	}

	return ""
}

func pick(record map[string]any, keys ...string) string {
	for _, key := range keys {
		if value, ok := record[key]; ok && value != nil {
			return fmt.Sprint(value)
		}
	}

	return ""
}

// startContainerLogs 以流式方式启动容器日志读取；调用方边读边发，避免整段日志入内存。
func startContainerLogs(ctx context.Context, id string, tail int) (io.ReadCloser, error) {
	if err := validateTarget(id); err != nil {
		return nil, err
	}

	cli, err := containerCLI()
	if err != nil {
		return nil, err
	}

	tail = clamp(tail, 1, 5000)
	cmd := exec.CommandContext(ctx, cli, "logs", "--tail", strconv.Itoa(tail), id)

	reader, writer := io.Pipe()
	cmd.Stdout = writer
	cmd.Stderr = writer

	if err := cmd.Start(); err != nil {
		_ = writer.Close()
		return nil, fmt.Errorf("读取容器日志失败: %w", err)
	}

	go func() {
		// podman/docker logs 常把正常日志写到 stderr；非零退出在已有输出时不算失败。
		_ = writer.CloseWithError(cmd.Wait())
	}()

	return reader, nil
}

func containerAction(ctx context.Context, action, id string) (string, error) {
	if err := validateTarget(id); err != nil {
		return "", err
	}

	cli, err := containerCLI()
	if err != nil {
		return "", err
	}

	cmd := exec.CommandContext(ctx, cli, action, id)
	output, err := cmd.CombinedOutput()
	if err != nil {
		return string(output), fmt.Errorf("%s %s 失败: %v", cli, action, err)
	}

	return string(output), nil
}

// validateTarget 拒绝空值与以 '-' 开头的参数，避免被当作 CLI 选项。
func validateTarget(value string) error {
	if value == "" || len(value) > 255 || strings.HasPrefix(value, "-") {
		return fmt.Errorf("非法的目标标识")
	}

	for _, char := range value {
		switch {
		case char >= 'a' && char <= 'z':
		case char >= 'A' && char <= 'Z':
		case char >= '0' && char <= '9':
		case char == '.', char == '_', char == '-', char == ':', char == '@', char == '/':
		default:
			return fmt.Errorf("目标标识包含非法字符")
		}
	}

	return nil
}

func clamp(value, min, max int) int {
	if value < min {
		return min
	}
	if value > max {
		return max
	}
	return value
}
