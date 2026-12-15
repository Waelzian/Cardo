package containercli

import (
	"os"
	"path"
	"path/filepath"
	"sort"
	"strings"
	"time"

	"cardo-agent/internal/api"
	"cardo-agent/internal/apisixtpl"
	"cardo-agent/internal/pluginpkg"
	"cardo-agent/internal/runtime"
)

func (e *Executor) pluginDir(stream bool) string {
	if stream {
		return e.opts.PluginsRoot + "/apisix/stream/plugins"
	}
	return e.opts.PluginsRoot + "/apisix/plugins"
}

func (e *Executor) ensurePluginWritable(stream bool) error {
	if !e.writableDirectory(e.opts.PluginsRoot) {
		return runtime.NewReason(
			"plugins_read_only",
			"插件目录只读，无法安装或卸载插件。",
			map[string]any{"path": e.opts.PluginsRoot, "position": positionName(stream)})
	}
	return nil
}

func positionName(stream bool) string {
	if stream {
		return "stream"
	}
	return "route"
}

func (e *Executor) InstallPlugin(pkg *pluginpkg.Package, knownHTTP, knownStream []string) ([]api.Step, error) {
	stream := contains(pkg.Manifest.Positions, "stream")

	var steps []api.Step
	if err := e.ensurePluginWritable(stream); err != nil {
		return steps, err
	}

	root := e.pluginDir(stream)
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

	doc.EnsureExtraLuaPath(e.opts.PluginsRoot + "/?.lua")
	doc.EnablePlugin(pkg.Manifest.Name, stream, choose(knownStream, knownHTTP, stream))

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
	if err := e.ensurePluginWritable(stream); err != nil {
		return steps, err
	}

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
	if err := e.ensurePluginWritable(stream); err != nil {
		return steps, err
	}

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
		return runtime.NewReason(
			"plugin_not_loaded",
			"插件未加入 APISIX 配置清单。",
			map[string]any{"plugin": name, "position": positionName(stream)})
	}

	entry := e.pluginDir(stream) + "/" + name + ".lua"
	if err := e.exec("test", "-f", entry); err != nil {
		return runtime.NewReason(
			"plugin_not_installed",
			"插件文件不存在。",
			map[string]any{"plugin": name, "path": entry})
	}
	return nil
}

func (e *Executor) backupPlugin(name string, stream bool) (string, error) {
	dir := filepath.Join(e.dataDir, "backups", "plugin-"+name+"-"+time.Now().Format("20060102-150405.000"))
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return "", err
	}
	if err := e.copyFromContainer(e.opts.ConfigPath, filepath.Join(dir, "config.yaml")); err != nil {
		return "", err
	}

	root := e.pluginDir(stream)
	entry := root + "/" + name + ".lua"
	if e.exec("test", "-f", entry) == nil {
		if err := e.copyFromContainer(entry, filepath.Join(dir, "entry.lua")); err != nil {
			return "", err
		}
	}

	lib := root + "/" + name
	if e.exec("test", "-d", lib) == nil {
		if err := e.copyFromContainer(lib, filepath.Join(dir, "lib")); err != nil {
			return "", err
		}
	}

	return dir, nil
}

func (e *Executor) restorePluginBackup(name string, stream bool) error {
	root := filepath.Join(e.dataDir, "backups")
	entries, err := os.ReadDir(root)
	if err != nil {
		return runtime.NewReason("backup_missing", "没有插件备份。", map[string]any{"plugin": name})
	}

	prefix := "plugin-" + name + "-"
	var candidates []string
	for _, entry := range entries {
		if entry.IsDir() && strings.HasPrefix(entry.Name(), prefix) {
			candidates = append(candidates, entry.Name())
		}
	}
	if len(candidates) == 0 {
		return runtime.NewReason("backup_missing", "没有该插件的备份。", map[string]any{"plugin": name})
	}

	sort.Strings(candidates)
	dir := filepath.Join(root, candidates[len(candidates)-1])

	if err := e.copyToContainer(filepath.Join(dir, "config.yaml"), e.opts.ConfigPath); err != nil {
		return err
	}

	pluginDir := e.pluginDir(stream)
	_ = e.exec("rm", "-f", pluginDir+"/"+name+".lua")
	_ = e.exec("rm", "-rf", pluginDir+"/"+name)

	if _, err := os.Stat(filepath.Join(dir, "entry.lua")); err == nil {
		if err := e.copyToContainer(filepath.Join(dir, "entry.lua"), pluginDir+"/"+name+".lua"); err != nil {
			return err
		}
	}
	if _, err := os.Stat(filepath.Join(dir, "lib")); err == nil {
		if err := e.copyToContainer(filepath.Join(dir, "lib"), pluginDir+"/"+name); err != nil {
			return err
		}
	}
	return nil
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
