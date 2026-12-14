package podman

import (
	"encoding/json"
	"fmt"
	"net"
	"os"
	"os/exec"
	"path"
	"path/filepath"
	"sort"
	"strconv"
	"strings"
	"time"

	"cardo-agent/internal/api"
	"cardo-agent/internal/apisixtpl"
	"cardo-agent/internal/config"
	"cardo-agent/internal/pluginpkg"
)

type Executor struct {
	cfg     config.Executor
	dataDir string
	podman  string
}

type inspectResult struct {
	Image string `json:"Image"`
	State struct {
		Running bool `json:"Running"`
	} `json:"State"`
	Config struct {
		Env []string `json:"Env"`
	} `json:"Config"`
	HostConfig struct {
		Binds        []string `json:"Binds"`
		NetworkMode  string   `json:"NetworkMode"`
		PortBindings map[string][]struct {
			HostIP   string `json:"HostIp"`
			HostPort string `json:"HostPort"`
		} `json:"PortBindings"`
		RestartPolicy struct {
			Name string `json:"Name"`
		} `json:"RestartPolicy"`
	} `json:"HostConfig"`
	NetworkSettings struct {
		Networks map[string]struct {
			IPAddress string `json:"IPAddress"`
		} `json:"Networks"`
	} `json:"NetworkSettings"`
}

func New(cfg config.Executor, dataDir string) (*Executor, error) {
	path := cfg.PodmanPath
	if path == "" {
		path = os.Getenv("CARDO_PODMAN")
	}
	if path == "" && os.Getenv("LOCALAPPDATA") != "" {
		candidate := filepath.Join(os.Getenv("LOCALAPPDATA"), "Programs", "Podman", "podman.exe")
		if _, err := os.Stat(candidate); err == nil {
			path = candidate
		}
	}
	if path == "" {
		if found, err := exec.LookPath("podman"); err == nil {
			path = found
		}
	}
	if path == "" {
		return nil, fmt.Errorf("找不到 podman；请配置 executor.podmanPath")
	}

	return &Executor{cfg: cfg, dataDir: dataDir, podman: path}, nil
}

func (e *Executor) Capabilities() (map[string]any, error) {
	info, err := e.inspect()
	if err != nil {
		return nil, err
	}

	configData, configErr := e.ReadConfig()
	var listeners []api.Listener
	var httpPlugins, streamPlugins []string
	var configHash string

	if configErr == nil {
		if doc, err := apisixtpl.Parse(configData); err == nil {
			listeners = doc.StreamListeners()
			httpPlugins, streamPlugins = doc.PluginLists()
			configHash = doc.Hash()
		}
	}

	version := e.apisixVersion()
	ports := e.publishedPorts(info)

	return map[string]any{
		"executors": []map[string]any{{
			"kind":           "podman",
			"available":      true,
			"container":      e.cfg.Container,
			"image":          info.Image,
			"apisixHome":     e.cfg.ApisixHome,
			"configPath":     e.cfg.ConfigPath,
			"configMode":     "container-copy",
			"pluginsRoot":    e.cfg.PluginsRoot,
			"reload":         "apisix-reload",
			"portMapping":    "published",
			"publishedPorts": ports,
		}},
		"apisix": map[string]any{
			"version":       version,
			"httpPlugins":   httpPlugins,
			"streamPlugins": streamPlugins,
			"streamEnabled": len(listeners) > 0,
		},
		"managedPlugins": e.managedPlugins(),
		"streamProxy": map[string]any{
			"tcp": tcpItems(listeners),
			"udp": udpItems(listeners),
		},
		"configHash": configHash,
	}, nil
}

func (e *Executor) InstallPlugin(pkg *pluginpkg.Package, knownHTTP, knownStream []string) ([]api.Step, error) {
	stream := contains(pkg.Manifest.Positions, "stream")
	root := e.pluginDir(stream)

	var steps []api.Step
	steps = append(steps, api.Step{Stage: "stage", Status: "succeeded"})

	if _, err := e.backupPlugin(pkg.Manifest.Name, stream); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "backup", Status: "succeeded"})

	if err := e.exec("mkdir", "-p", root); err != nil {
		return steps, err
	}

	for name, data := range pkg.Files {
		target := root + "/" + name
		if strings.HasPrefix(name, "lib/") {
			target = root + "/" + pkg.Manifest.Name + "/" + strings.TrimPrefix(name, "lib/")
			if err := e.exec("mkdir", "-p", path.Dir(target)); err != nil {
				return steps, err
			}
		}
		if err := e.copyToContainerBytes(data, target); err != nil {
			return steps, err
		}
	}
	steps = append(steps, api.Step{Stage: "install", Status: "succeeded"})

	configData, err := e.ReadConfig()
	if err != nil {
		return steps, err
	}
	doc, err := apisixtpl.Parse(configData)
	if err != nil {
		return steps, err
	}
	doc.EnsureExtraLuaPath(e.cfg.PluginsRoot + "/?.lua")
	doc.EnablePlugin(pkg.Manifest.Name, stream, choose(knownStream, knownHTTP, stream))
	if debug, err := doc.Bytes(); err == nil {
		_ = os.WriteFile(filepath.Join(e.dataDir, "debug-installed-config.yaml"), debug, 0o600)
	}
	if err := e.WriteConfig(doc); err != nil {
		return steps, err
	}

	if err := e.restart(); err != nil {
		_ = e.restorePluginBackup(pkg.Manifest.Name, stream)
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})

	if err := e.verifyPlugin(pkg.Manifest.Name, stream); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "verify", Status: "succeeded"})

	return steps, nil
}

func (e *Executor) UninstallPlugin(name string, stream bool) ([]api.Step, error) {
	var steps []api.Step
	if _, err := e.backupPlugin(name, stream); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "backup", Status: "succeeded"})

	root := e.pluginDir(stream)
	_ = e.exec("rm", "-f", root+"/"+name+".lua")
	_ = e.exec("rm", "-rf", root+"/"+name)
	steps = append(steps, api.Step{Stage: "uninstall", Status: "succeeded"})

	configData, err := e.ReadConfig()
	if err != nil {
		return steps, err
	}
	doc, err := apisixtpl.Parse(configData)
	if err != nil {
		return steps, err
	}
	doc.DisablePlugin(name, stream)
	if err := e.WriteConfig(doc); err != nil {
		return steps, err
	}
	if err := e.restart(); err != nil {
		_ = e.restorePluginBackup(name, stream)
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})
	return steps, nil
}

func (e *Executor) RollbackPlugin(name string, stream bool) ([]api.Step, error) {
	var steps []api.Step
	if err := e.restorePluginBackup(name, stream); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "rollback", Status: "succeeded"})
	if err := e.restart(); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})
	return steps, nil
}

func (e *Executor) VerifyPlugin(name string, stream bool) ([]api.Step, error) {
	if err := e.verifyPlugin(name, stream); err != nil {
		return nil, err
	}
	return []api.Step{{Stage: "verify", Status: "succeeded"}}, nil
}

func (e *Executor) ApplyStreamProfile(listeners []api.Listener) ([]api.Step, error) {
	var steps []api.Step
	if err := e.backupConfig(); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "backup", Status: "succeeded"})

	if err := e.ensurePorts(listeners); err != nil {
		_ = e.restoreLatestConfig()
		return steps, err
	}

	configData, err := e.ReadConfig()
	if err != nil {
		return steps, err
	}
	doc, err := apisixtpl.Parse(configData)
	if err != nil {
		return steps, err
	}
	doc.SetStreamListeners(listeners)
	if err := e.WriteConfig(doc); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "install", Status: "succeeded"})

	if err := e.reload(); err != nil {
		_ = e.restoreLatestConfig()
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})

	for _, listener := range listeners {
		address := fmt.Sprintf("127.0.0.1:%d", listener.Port)
		conn, err := net.DialTimeout("tcp", address, 2*time.Second)
		if err != nil {
			return steps, fmt.Errorf("端口 %d 未监听: %w", listener.Port, err)
		}
		_ = conn.Close()
	}
	steps = append(steps, api.Step{Stage: "verify", Status: "succeeded"})
	return steps, nil
}

func (e *Executor) RollbackStreamProfile() ([]api.Step, error) {
	var steps []api.Step
	if err := e.restoreLatestConfig(); err != nil {
		return steps, err
	}
	if err := e.reload(); err != nil {
		return steps, err
	}
	return append(steps, api.Step{Stage: "rollback", Status: "succeeded"}), nil
}

func (e *Executor) Reload() ([]api.Step, error) {
	if err := e.reload(); err != nil {
		return nil, err
	}
	return []api.Step{{Stage: "reload", Status: "succeeded"}}, nil
}

func (e *Executor) ReadConfig() ([]byte, error) {
	temp, err := os.CreateTemp(e.dataDir, "config-*.yaml")
	if err != nil {
		return nil, err
	}
	path := temp.Name()
	_ = temp.Close()
	defer os.Remove(path)

	if err := e.run("cp", e.cfg.Container+":"+e.cfg.ConfigPath, path); err != nil {
		return nil, err
	}
	return os.ReadFile(path)
}

func (e *Executor) WriteConfig(doc *apisixtpl.Document) error {
	data, err := doc.Bytes()
	if err != nil {
		return err
	}
	temp, err := os.CreateTemp(e.dataDir, "config-*.yaml")
	if err != nil {
		return err
	}
	path := temp.Name()
	defer os.Remove(path)

	if _, err := temp.Write(data); err != nil {
		_ = temp.Close()
		return err
	}
	_ = temp.Close()

	return e.run("cp", path, e.cfg.Container+":"+e.cfg.ConfigPath)
}

func (e *Executor) pluginDir(stream bool) string {
	if stream {
		return e.cfg.PluginsRoot + "/apisix/stream/plugins"
	}
	return e.cfg.PluginsRoot + "/apisix/plugins"
}

func (e *Executor) verifyPlugin(name string, stream bool) error {
	configData, err := e.ReadConfig()
	if err != nil {
		return err
	}
	doc, err := apisixtpl.Parse(configData)
	if err != nil {
		return err
	}
	httpPlugins, streamPlugins := doc.PluginLists()
	list := httpPlugins
	if stream {
		list = streamPlugins
	}
	if !contains(list, name) {
		return fmt.Errorf("插件 %s 未加入配置清单", name)
	}
	return e.exec("test", "-f", e.pluginDir(stream)+"/"+name+".lua")
}

func (e *Executor) restart() error {
	if err := e.run("restart", e.cfg.Container); err != nil {
		return err
	}
	deadline := time.Now().Add(30 * time.Second)
	for time.Now().Before(deadline) {
		info, err := e.inspect()
		if err == nil && info.State.Running {
			return nil
		}
		time.Sleep(time.Second)
	}
	return fmt.Errorf("APISIX 容器未在超时内恢复")
}

func (e *Executor) reload() error {
	if err := e.exec("apisix", "reload"); err == nil {
		return nil
	}
	if err := e.run("restart", e.cfg.Container); err != nil {
		return err
	}
	deadline := time.Now().Add(30 * time.Second)
	for time.Now().Before(deadline) {
		info, err := e.inspect()
		if err == nil && info.State.Running {
			return nil
		}
		time.Sleep(time.Second)
	}
	return fmt.Errorf("APISIX 容器未在超时内恢复")
}

func (e *Executor) backupPlugin(name string, stream bool) (string, error) {
	dir := filepath.Join(e.dataDir, "backups", "plugin-"+name+"-"+time.Now().Format("20060102-150405.000"))
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return "", err
	}
	if err := e.run("cp", e.cfg.Container+":"+e.cfg.ConfigPath, filepath.Join(dir, "config.yaml")); err != nil {
		return "", err
	}

	root := e.pluginDir(stream)
	entry := root + "/" + name + ".lua"
	if e.exec("test", "-f", entry) == nil {
		if err := e.run("cp", e.cfg.Container+":"+entry, filepath.Join(dir, "entry.lua")); err != nil {
			return "", err
		}
	}

	lib := root + "/" + name
	if e.exec("test", "-d", lib) == nil {
		if err := e.run("cp", e.cfg.Container+":"+lib, filepath.Join(dir, "lib")); err != nil {
			return "", err
		}
	}

	return dir, nil
}

func (e *Executor) restorePluginBackup(name string, stream bool) error {
	root := filepath.Join(e.dataDir, "backups")
	entries, err := os.ReadDir(root)
	if err != nil {
		return err
	}

	prefix := "plugin-" + name + "-"
	var candidates []string
	for _, entry := range entries {
		if entry.IsDir() && strings.HasPrefix(entry.Name(), prefix) {
			candidates = append(candidates, entry.Name())
		}
	}
	if len(candidates) == 0 {
		return fmt.Errorf("没有插件 %s 的备份", name)
	}
	sort.Strings(candidates)
	dir := filepath.Join(root, candidates[len(candidates)-1])

	if err := e.run("cp", filepath.Join(dir, "config.yaml"), e.cfg.Container+":"+e.cfg.ConfigPath); err != nil {
		return err
	}

	pluginDir := e.pluginDir(stream)
	_ = e.exec("rm", "-f", pluginDir+"/"+name+".lua")
	_ = e.exec("rm", "-rf", pluginDir+"/"+name)

	if _, err := os.Stat(filepath.Join(dir, "entry.lua")); err == nil {
		if err := e.run("cp", filepath.Join(dir, "entry.lua"), e.cfg.Container+":"+pluginDir+"/"+name+".lua"); err != nil {
			return err
		}
	}
	if _, err := os.Stat(filepath.Join(dir, "lib")); err == nil {
		if err := e.run("cp", filepath.Join(dir, "lib"), e.cfg.Container+":"+pluginDir+"/"+name); err != nil {
			return err
		}
	}
	return nil
}

func (e *Executor) backupConfig() error {
	dir := filepath.Join(e.dataDir, "backups", time.Now().Format("20060102-150405.000"))
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return err
	}
	return e.run("cp", e.cfg.Container+":"+e.cfg.ConfigPath, filepath.Join(dir, "config.yaml"))
}

func (e *Executor) restoreLatestConfig() error {
	dir, err := e.latestBackup()
	if err != nil {
		return err
	}
	return e.run("cp", filepath.Join(dir, "config.yaml"), e.cfg.Container+":"+e.cfg.ConfigPath)
}

func (e *Executor) latestBackup() (string, error) {
	root := filepath.Join(e.dataDir, "backups")
	entries, err := os.ReadDir(root)
	if err != nil {
		return "", err
	}
	var names []string
	for _, entry := range entries {
		if entry.IsDir() {
			names = append(names, entry.Name())
		}
	}
	if len(names) == 0 {
		return "", fmt.Errorf("没有可用的配置备份")
	}
	sort.Strings(names)
	return filepath.Join(root, names[len(names)-1]), nil
}

func (e *Executor) copyToContainerBytes(data []byte, target string) error {
	temp, err := os.CreateTemp(e.dataDir, "upload-*")
	if err != nil {
		return err
	}
	path := temp.Name()
	defer os.Remove(path)
	if _, err := temp.Write(data); err != nil {
		_ = temp.Close()
		return err
	}
	_ = temp.Close()
	return e.run("cp", path, e.cfg.Container+":"+target)
}

func (e *Executor) exec(args ...string) error {
	return e.run(append([]string{"exec", e.cfg.Container}, args...)...)
}

func (e *Executor) run(args ...string) error {
	command := exec.Command(e.podman, args...)
	output, err := command.CombinedOutput()
	if err != nil {
		message := strings.TrimSpace(string(output))
		if len(message) > 800 {
			message = message[:800]
		}
		return fmt.Errorf("podman %s 失败: %s", args[0], message)
	}
	return nil
}

func (e *Executor) inspect() (*inspectResult, error) {
	command := exec.Command(e.podman, "inspect", e.cfg.Container)
	output, err := command.Output()
	if err != nil {
		return nil, fmt.Errorf("检查容器失败: %w", err)
	}
	var results []inspectResult
	if err := json.Unmarshal(output, &results); err != nil || len(results) == 0 {
		return nil, fmt.Errorf("容器信息不合法")
	}
	return &results[0], nil
}

func (e *Executor) apisixVersion() string {
	command := exec.Command(e.podman, "exec", e.cfg.Container, "apisix", "version")
	output, err := command.Output()
	if err != nil {
		return ""
	}
	fields := strings.Fields(string(output))
	if len(fields) >= 2 {
		return fields[len(fields)-1]
	}
	return strings.TrimSpace(string(output))
}

func (e *Executor) publishedPorts(info *inspectResult) []int {
	var ports []int
	for key := range info.HostConfig.PortBindings {
		parts := strings.Split(key, "/")
		if len(parts) == 0 {
			continue
		}
		if port, err := strconv.Atoi(parts[0]); err == nil {
			ports = append(ports, port)
		}
	}
	sort.Ints(ports)
	return ports
}

func (e *Executor) managedPlugins() []map[string]any {
	root := e.pluginDir(false)
	command := exec.Command(e.podman, "exec", e.cfg.Container, "sh", "-c", "ls -1 "+root+"/*.lua 2>/dev/null || true")
	output, _ := command.Output()
	var result []map[string]any
	for _, line := range strings.Split(strings.TrimSpace(string(output)), "\n") {
		name := strings.TrimSuffix(filepath.Base(strings.TrimSpace(line)), ".lua")
		if name != "" && name != "*" {
			result = append(result, map[string]any{"name": name, "positions": []string{"route"}})
		}
	}
	return result
}

func (e *Executor) ensurePorts(listeners []api.Listener) error {
	info, err := e.inspect()
	if err != nil {
		return err
	}
	published := map[int]bool{}
	for _, port := range e.publishedPorts(info) {
		published[port] = true
	}
	var missing []api.Listener
	for _, listener := range listeners {
		if !published[listener.Port] {
			missing = append(missing, listener)
		}
	}
	if len(missing) == 0 {
		return nil
	}

	for _, listener := range missing {
		if listener.Protocol == "udp" {
			conn, err := net.ListenPacket("udp", fmt.Sprintf("127.0.0.1:%d", listener.Port))
			if err != nil {
				return fmt.Errorf("宿主 UDP 端口 %d 已被占用: %w", listener.Port, err)
			}
			_ = conn.Close()
			continue
		}
		conn, err := net.Listen("tcp", fmt.Sprintf("127.0.0.1:%d", listener.Port))
		if err != nil {
			return fmt.Errorf("宿主 TCP 端口 %d 已被占用: %w", listener.Port, err)
		}
		_ = conn.Close()
	}

	base := []string{"create", "--name", e.cfg.Container}
	networkName := info.HostConfig.NetworkMode
	networkIP := ""
	for name, network := range info.NetworkSettings.Networks {
		if name != "" {
			networkName = name
			networkIP = network.IPAddress
			break
		}
	}
	if networkName != "" {
		base = append(base, "--network", networkName)
		if networkIP != "" {
			base = append(base, "--ip", networkIP)
		}
	}
	for _, env := range info.Config.Env {
		if strings.HasPrefix(env, "PATH=") || strings.HasPrefix(env, "HOSTNAME=") || strings.HasPrefix(env, "HOME=") {
			continue
		}
		base = append(base, "-e", env)
	}
	for _, bind := range info.HostConfig.Binds {
		base = append(base, "-v", bind)
	}
	for key, bindings := range info.HostConfig.PortBindings {
		for _, binding := range bindings {
			host := binding.HostIP
			if host == "" {
				host = "127.0.0.1"
			}
			base = append(base, "-p", fmt.Sprintf("%s:%s:%s", host, binding.HostPort, key))
		}
	}

	original := append(append([]string(nil), base...), info.Image)
	next := append([]string(nil), base...)
	for _, listener := range missing {
		protocol := "tcp"
		if listener.Protocol == "udp" {
			protocol = "udp"
		}
		next = append(next, "-p", fmt.Sprintf("127.0.0.1:%d:%d/%s", listener.Port, listener.Port, protocol))
	}
	next = append(next, info.Image)

	preserve := filepath.Join(e.dataDir, "recreate-backup")
	_ = os.RemoveAll(preserve)
	_ = os.MkdirAll(preserve, 0o700)
	_ = e.run("cp", e.cfg.Container+":"+e.cfg.ConfigPath, filepath.Join(preserve, "config.yaml"))
	_ = e.run("cp", e.cfg.Container+":"+e.cfg.PluginsRoot, filepath.Join(preserve, "plugins"))

	restore := func() {
		_ = e.run("rm", "-f", e.cfg.Container)
		if err := e.run(original...); err != nil {
			return
		}
		if _, err := os.Stat(filepath.Join(preserve, "config.yaml")); err == nil {
			_ = e.run("cp", filepath.Join(preserve, "config.yaml"), e.cfg.Container+":"+e.cfg.ConfigPath)
		}
		if err := e.run("start", e.cfg.Container); err != nil {
			return
		}
		e.restorePreservedPlugins(preserve)
		_ = e.run("restart", e.cfg.Container)
	}

	if err := e.run("rm", "-f", e.cfg.Container); err != nil {
		return err
	}
	if err := e.run(next...); err != nil {
		restore()
		return err
	}
	if _, err := os.Stat(filepath.Join(preserve, "config.yaml")); err == nil {
		_ = e.run("cp", filepath.Join(preserve, "config.yaml"), e.cfg.Container+":"+e.cfg.ConfigPath)
	}
	if err := e.run("start", e.cfg.Container); err != nil {
		restore()
		return err
	}
	e.restorePreservedPlugins(preserve)
	_ = e.run("restart", e.cfg.Container)
	return nil
}

func (e *Executor) restorePreservedPlugins(preserve string) {
	if _, err := os.Stat(filepath.Join(preserve, "plugins")); err != nil {
		return
	}

	for attempt := 0; attempt < 15; attempt++ {
		if info, err := e.inspect(); err == nil && info.State.Running {
			break
		}
		time.Sleep(time.Second)
	}
	time.Sleep(2 * time.Second)

	_ = filepath.Walk(filepath.Join(preserve, "plugins"), func(filePath string, info os.FileInfo, walkErr error) error {
		if walkErr != nil || info == nil || info.IsDir() {
			return nil
		}
		relative, relErr := filepath.Rel(filepath.Join(preserve, "plugins"), filePath)
		if relErr != nil {
			return nil
		}
		target := e.cfg.PluginsRoot + "/" + filepath.ToSlash(relative)
		_ = e.exec("mkdir", "-p", path.Dir(target))
		_ = e.run("cp", filePath, e.cfg.Container+":"+target)
		return nil
	})
}

func tcpItems(listeners []api.Listener) []any {
	var items []any
	for _, listener := range listeners {
		if listener.Protocol != "tcp" {
			continue
		}
		item := map[string]any{"addr": listener.Port}
		if listener.Tls {
			item["tls"] = true
		}
		if listener.TlsPassthrough {
			item["tlsPassthrough"] = true
		}
		items = append(items, item)
	}
	return items
}

func udpItems(listeners []api.Listener) []any {
	var items []any
	for _, listener := range listeners {
		if listener.Protocol == "udp" {
			items = append(items, listener.Port)
		}
	}
	return items
}

func contains(items []string, value string) bool {
	for _, item := range items {
		if item == value {
			return true
		}
	}
	return false
}

func choose(primary, fallback []string, usePrimary bool) []string {
	if usePrimary {
		return primary
	}
	return fallback
}
