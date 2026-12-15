package containercli

import (
	"os"
	"os/exec"
	"path/filepath"
	"strings"

	"cardo-agent/internal/runtime"
)

// Options 是容器运行时的连接参数；Kind 决定使用 podman 还是 docker CLI。
type Options struct {
	Kind                 string
	Binary               string
	Container            string
	ApisixHome           string
	ConfigPath           string
	PluginsRoot          string
	StreamPortRangeStart int
	StreamPortRangeEnd   int
	DataDir              string
	AgentVersion         string
}

// Executor 用容器 CLI 的固定 argv 操作 APISIX 容器；不拼接 shell 命令。
type Executor struct {
	opts     Options
	kind     string
	binary   string
	dataDir  string
	siblings []runtime.RuntimeInfo
}

// Detect 按显式 kind → podman → docker 的顺序探测，返回可管理实例的运行时。
// 所有尝试都会写入能力清单的 runtimes[]，未选中的运行时带原因码上报。
func Detect(opts Options) (*Executor, *runtime.Manifest, error) {
	preferred := runtime.NormalizeKind(opts.Kind)
	order := []string{runtime.KindPodman, runtime.KindDocker}
	if preferred != runtime.KindAuto {
		order = []string{preferred}
	}

	var (
		selected        *Executor
		infos           []runtime.RuntimeInfo
		attempts        []string
		availableReason string
	)

	for _, kind := range order {
		candidate, err := New(withKind(opts, kind))
		if err != nil {
			infos = append(infos, unavailable(kind, err, opts.Container))
			attempts = append(attempts, kind+": "+runtime.Code(err))
			continue
		}

		info, _, manifestErr := candidate.probe()
		if manifestErr != nil {
			infos = append(infos, unavailable(kind, manifestErr, opts.Container))
			attempts = append(attempts, kind+": "+runtime.Code(manifestErr))
			continue
		}

		infos = append(infos, info)
		attempts = append(attempts, kind+": "+resourceState(info))

		if info.Available && info.ReasonCode != nil && availableReason == "" {
			availableReason = *info.ReasonCode
		}

		if selected == nil && info.Resource.Kind == "container" && info.ReasonCode == nil {
			selected = candidate
		}
	}

	if selected == nil {
		if availableReason != "" {
			return nil, nil, runtime.NewReason(
				availableReason,
				"已找到容器运行时，但 APISIX 容器不可管理。",
				map[string]any{"attempts": strings.Join(attempts, "; "), "container": opts.Container})
		}

		return nil, nil, runtime.NewReason(
			"runtime_missing",
			"未找到可管理的 APISIX 容器；请确认运行时可用且容器名正确。",
			map[string]any{"attempts": strings.Join(attempts, "; "), "container": opts.Container})
	}

	others := make([]runtime.RuntimeInfo, 0, len(infos))
	for _, info := range infos {
		if info.Kind != selected.kind {
			others = append(others, info)
		}
	}
	selected.siblings = others

	manifest, err := selected.Manifest()
	if err != nil {
		return nil, nil, err
	}
	return selected, manifest, nil
}

// New 解析指定 kind 的可执行文件；运行时本身不可调用时返回 runtime_missing。
func New(opts Options) (*Executor, error) {
	kind := runtime.NormalizeKind(opts.Kind)
	if kind == runtime.KindAuto {
		return nil, runtime.NewReason("runtime_kind_required", "自动探测未指定运行时。", nil)
	}
	if kind != runtime.KindPodman && kind != runtime.KindDocker {
		return nil, runtime.NewReason(
			"operation_unsupported",
			"当前代理只支持 container.podman 与 container.docker。",
			map[string]any{"kind": kind})
	}

	binary, err := resolveBinary(kind, opts.Binary)
	if err != nil {
		return nil, err
	}

	return &Executor{
		opts:    withKind(opts, kind),
		kind:    kind,
		binary:  binary,
		dataDir: opts.DataDir,
	}, nil
}

func withKind(opts Options, kind string) Options {
	if runtime.NormalizeKind(opts.Kind) != runtime.NormalizeKind(kind) {
		opts.Binary = ""
	}
	opts.Kind = kind
	return opts
}

func resolveBinary(kind, configured string) (string, error) {
	name := runtime.BinaryName(kind)

	if configured != "" {
		if _, err := os.Stat(configured); err != nil {
			return "", runtime.NewReason(
				"runtime_missing",
				"配置的运行时可执行文件不存在。",
				map[string]any{"path": configured, "kind": kind})
		}
		return configured, nil
	}

	if env := os.Getenv("CARDO_" + strings.ToUpper(name)); env != "" {
		if _, err := os.Stat(env); err == nil {
			return env, nil
		}
	}

	if name == "podman" && os.Getenv("LOCALAPPDATA") != "" {
		candidate := filepath.Join(os.Getenv("LOCALAPPDATA"), "Programs", "Podman", "podman.exe")
		if _, err := os.Stat(candidate); err == nil {
			return candidate, nil
		}
	}

	found, err := exec.LookPath(name)
	if err != nil {
		return "", runtime.NewReason(
			"runtime_missing",
			"找不到运行时可执行文件。",
			map[string]any{"binary": name, "kind": kind})
	}
	return found, nil
}

func unavailable(kind string, err error, container string) runtime.RuntimeInfo {
	code := runtime.Code(err)
	return runtime.RuntimeInfo{
		Kind:       kind,
		Available:  false,
		ReasonCode: &code,
		Engine:     runtime.EngineInfo{Name: runtime.BinaryName(kind)},
		Resource:   runtime.ResourceInfo{Kind: "container", Ref: container},
		Operations: []string{},
	}
}

func resourceState(info runtime.RuntimeInfo) string {
	if info.ReasonCode != nil {
		return *info.ReasonCode
	}
	if info.Resource.Running {
		return "running"
	}
	return "stopped"
}

// Ensure Interface 编译期校验。
var _ runtime.Runtime = (*Executor)(nil)
