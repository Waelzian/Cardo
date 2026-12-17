package containercli

import (
	"encoding/json"
	"strings"

	"cardo-agent/internal/runtime"
)

func (e *Executor) engineVersion() string {
	output, err := e.output("--version")
	if err != nil {
		return ""
	}
	fields := strings.Fields(strings.TrimSpace(output))
	if len(fields) == 0 {
		return ""
	}
	return fields[len(fields)-1]
}

func (e *Executor) apisixVersion() string {
	output, err := e.output("exec", e.opts.Container, "apisix", "version")
	if err != nil {
		return ""
	}
	fields := strings.Fields(strings.TrimSpace(output))
	if len(fields) >= 2 {
		return fields[len(fields)-1]
	}
	return strings.TrimSpace(output)
}

func (e *Executor) inspect() (*inspectResult, error) {
	output, err := e.output("inspect", e.opts.Container)
	if err != nil {
		return nil, err
	}

	var results []inspectResult
	if err := json.Unmarshal([]byte(output), &results); err != nil || len(results) == 0 {
		return nil, runtime.NewReason("container_missing", "容器信息不合法。", nil)
	}
	return &results[0], nil
}

func inspectReason(err error) string {
	message := strings.ToLower(err.Error())
	switch {
	case strings.Contains(message, "permission denied"):
		return "permission_denied"
	case strings.Contains(message, "no such") || strings.Contains(message, "not found") || strings.Contains(message, "does not exist"):
		return "container_missing"
	default:
		return "command_failed"
	}
}

// writablePath 通过容器 inspect 的挂载/根文件系统只读标志判断可写性，避免执行 touch/mkdir 产生副作用。
func (e *Executor) writablePath(path string) bool {
	inspected, err := e.inspect()
	if err != nil {
		return false
	}

	best := ""
	writable := !inspected.HostConfig.ReadonlyRootfs
	for _, mount := range inspected.Mounts {
		dest := strings.TrimRight(mount.Destination, "/")
		if dest == "" {
			dest = "/"
		}
		p := path
		if dest != "/" {
			if p != dest && !strings.HasPrefix(p, dest+"/") {
				continue
			}
		}
		if len(dest) >= len(best) {
			best = dest
			writable = mount.RW
		}
	}

	return writable
}

func (e *Executor) writableFile(path string) bool {
	return e.writablePath(path)
}

func (e *Executor) writableDirectory(path string) bool {
	return e.writablePath(path)
}

func (e *Executor) managedPlugins() []runtime.ManagedPlugin {
	var result []runtime.ManagedPlugin
	for _, position := range []struct {
		dir       string
		positions []string
	}{
		{e.pluginDir(false), []string{"route"}},
		{e.pluginDir(true), []string{"stream"}},
	} {
		output, err := e.output("exec", e.opts.Container, "ls", "-1", position.dir)
		if err != nil {
			continue
		}
		for _, line := range strings.Split(strings.TrimSpace(output), "\n") {
			name := strings.TrimSuffix(strings.TrimSpace(line), ".lua")
			if name == "" || strings.Contains(name, " ") {
				continue
			}
			if strings.HasSuffix(strings.TrimSpace(line), ".lua") {
				result = append(result, runtime.ManagedPlugin{Name: name, Positions: position.positions})
			}
		}
	}
	return result
}
