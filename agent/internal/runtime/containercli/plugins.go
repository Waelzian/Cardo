package containercli

import (
	"context"
	"fmt"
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

func (e *Executor) InstallPlugin(
	ctx context.Context,
	pkg *pluginpkg.Package,
	knownHTTP, knownStream []string,
) ([]api.Step, error) {
	stream := contains(pkg.Manifest.Positions, "stream")

	var steps []api.Step
	if err := e.ensurePluginWritable(stream); err != nil {
		return steps, err
	}

	root := e.pluginDir(stream)
	steps = append(steps, api.Step{Stage: "stage", Status: "succeeded"})

	if _, err := e.backupPlugin(ctx, pkg.Manifest.Name, stream); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "backup", Status: "succeeded"})

	if err := e.execCtx(ctx, "mkdir", "-p", root); err != nil {
		return steps, err
	}

	for name, data := range pkg.Files {
		target := root + "/" + name
		if strings.HasPrefix(name, "lib/") {
			target = root + "/" + pkg.Manifest.Name + "/" + strings.TrimPrefix(name, "lib/")
			if err := e.execCtx(ctx, "mkdir", "-p", path.Dir(target)); err != nil {
				return steps, err
			}
		}
		if err := e.copyToContainerBytesCtx(ctx, data, target); err != nil {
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

	if err := e.WriteConfig(ctx, doc); err != nil {
		return steps, err
	}

	if err := e.restart(ctx); err != nil {
		return steps, e.restorePluginAfterFailure(pkg.Manifest.Name, stream, err)
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})

	if err := e.verifyPlugin(ctx, pkg.Manifest.Name, stream); err != nil {
		return steps, e.restorePluginAfterFailure(pkg.Manifest.Name, stream, err)
	}
	steps = append(steps, api.Step{Stage: "verify", Status: "succeeded"})

	return steps, nil
}

func (e *Executor) UninstallPlugin(ctx context.Context, name string, stream bool) ([]api.Step, error) {
	var steps []api.Step
	if err := e.ensurePluginWritable(stream); err != nil {
		return steps, err
	}

	if _, err := e.backupPlugin(ctx, name, stream); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "backup", Status: "succeeded"})

	root := e.pluginDir(stream)
	_ = e.execCtx(ctx, "rm", "-f", root+"/"+name+".lua")
	_ = e.execCtx(ctx, "rm", "-rf", root+"/"+name)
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

	if err := e.WriteConfig(ctx, doc); err != nil {
		return steps, err
	}
	if err := e.restart(ctx); err != nil {
		return steps, e.restorePluginAfterFailure(name, stream, err)
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})
	return steps, nil
}

func (e *Executor) RollbackPlugin(ctx context.Context, name string, stream bool) ([]api.Step, error) {
	var steps []api.Step
	if err := e.ensurePluginWritable(stream); err != nil {
		return steps, err
	}

	if err := e.restorePluginBackup(ctx, name, stream); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "rollback", Status: "succeeded"})

	if err := e.restart(ctx); err != nil {
		return steps, err
	}
	steps = append(steps, api.Step{Stage: "reload", Status: "succeeded"})
	return steps, nil
}

func (e *Executor) VerifyPlugin(ctx context.Context, name string, stream bool) ([]api.Step, error) {
	if err := e.verifyPlugin(ctx, name, stream); err != nil {
		return nil, err
	}
	return []api.Step{{Stage: "verify", Status: "succeeded"}}, nil
}

func (e *Executor) restorePluginAfterFailure(name string, stream bool, cause error) error {
	cleanupCtx, cancel := context.WithTimeout(context.Background(), 15*time.Second)
	defer cancel()

	if err := e.restorePluginBackup(cleanupCtx, name, stream); err != nil {
		return fmt.Errorf("%w (恢复插件备份失败: %v)", cause, err)
	}
	_ = e.reload(cleanupCtx)
	return cause
}

func (e *Executor) verifyPlugin(ctx context.Context, name string, stream bool) error {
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
	if err := e.execCtx(ctx, "test", "-f", entry); err != nil {
		return runtime.NewReason(
			"plugin_not_installed",
			"插件文件不存在。",
			map[string]any{"plugin": name, "path": entry})
	}
	return nil
}

func (e *Executor) backupPlugin(ctx context.Context, name string, stream bool) (string, error) {
	root := filepath.Join(e.dataDir, "backups")
	if err := os.MkdirAll(root, 0o700); err != nil {
		return "", err
	}
	dir := filepath.Join(root, "plugin-"+name+"-"+time.Now().Format("20060102-150405.000000"))
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return "", err
	}
	if err := e.copyFromContainerCtx(ctx, e.opts.ConfigPath, filepath.Join(dir, "config.yaml")); err != nil {
		return "", err
	}

	pluginRoot := e.pluginDir(stream)
	entry := pluginRoot + "/" + name + ".lua"
	if e.execCtx(ctx, "test", "-f", entry) == nil {
		if err := e.copyFromContainerCtx(ctx, entry, filepath.Join(dir, "entry.lua")); err != nil {
			return "", err
		}
	}

	lib := pluginRoot + "/" + name
	if e.execCtx(ctx, "test", "-d", lib) == nil {
		if err := e.copyFromContainerCtx(ctx, lib, filepath.Join(dir, "lib")); err != nil {
			return "", err
		}
	}

	return dir, nil
}

func (e *Executor) latestPluginBackup(name string) (string, error) {
	root := filepath.Join(e.dataDir, "backups")
	entries, err := os.ReadDir(root)
	if err != nil {
		return "", runtime.NewReason("backup_missing", "没有插件备份。", map[string]any{"plugin": name})
	}

	prefix := "plugin-" + name + "-"
	var candidates []string
	for _, entry := range entries {
		if entry.IsDir() && strings.HasPrefix(entry.Name(), prefix) {
			candidates = append(candidates, entry.Name())
		}
	}
	if len(candidates) == 0 {
		return "", runtime.NewReason("backup_missing", "没有该插件的备份。", map[string]any{"plugin": name})
	}

	sort.Strings(candidates)
	return filepath.Join(root, candidates[len(candidates)-1]), nil
}

// restorePluginBackup 只恢复该插件相关文件，并按备份配置调整插件启停，保留其他插件与配置。
func (e *Executor) restorePluginBackup(ctx context.Context, name string, stream bool) error {
	dir, err := e.latestPluginBackup(name)
	if err != nil {
		return err
	}

	backupConfig, err := os.ReadFile(filepath.Join(dir, "config.yaml"))
	if err != nil {
		return runtime.NewReason(
			"backup_missing",
			"插件备份配置不可读。",
			map[string]any{"plugin": name, "reason": err.Error()})
	}

	backupDoc, err := apisixtpl.Parse(backupConfig)
	if err != nil {
		return err
	}
	backupHTTP, backupStream := backupDoc.PluginLists()
	hadPlugin := contains(backupHTTP, name)
	if stream {
		hadPlugin = contains(backupStream, name)
	}

	currentData, err := e.ReadConfig()
	if err != nil {
		return err
	}
	currentDoc, err := apisixtpl.Parse(currentData)
	if err != nil {
		return err
	}

	if hadPlugin {
		if len(backupHTTP) > 0 || len(backupStream) > 0 {
			currentDoc.EnsureExtraLuaPath(e.opts.PluginsRoot + "/?.lua")
		}
		currentDoc.EnablePlugin(name, stream, nil)
	} else {
		currentDoc.DisablePlugin(name, stream)
	}

	if err := e.WriteConfig(ctx, currentDoc); err != nil {
		return err
	}

	pluginRoot := e.pluginDir(stream)
	_ = e.execCtx(ctx, "rm", "-f", pluginRoot+"/"+name+".lua")
	_ = e.execCtx(ctx, "rm", "-rf", pluginRoot+"/"+name)

	if _, err := os.Stat(filepath.Join(dir, "entry.lua")); err == nil {
		if err := e.copyToContainerCtx(ctx, filepath.Join(dir, "entry.lua"), pluginRoot+"/"+name+".lua"); err != nil {
			return err
		}
	}
	if _, err := os.Stat(filepath.Join(dir, "lib")); err == nil {
		if err := e.copyToContainerCtx(ctx, filepath.Join(dir, "lib"), pluginRoot+"/"+name); err != nil {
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
