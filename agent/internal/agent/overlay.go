package agent

import (
	"encoding/json"
	"fmt"
	"log"
	"os"
	"path/filepath"
	"sort"

	"cardo-agent/internal/api"
	"cardo-agent/internal/apisixtpl"
	"cardo-agent/internal/runtime"
)

// managedOverlay 是代理在实例本地维护的受管覆盖：第三方插件清单与四层监听。
// 应用商店重部署会重写基础 config.yaml；代理按 hash 变化重新应用这些条目。
type managedOverlay struct {
	ConfigHash    string         `json:"configHash,omitempty"`
	HTTPPlugins   []string       `json:"httpPlugins,omitempty"`
	StreamPlugins []string       `json:"streamPlugins,omitempty"`
	Listeners     []api.Listener `json:"listeners,omitempty"`
}

func (r *Runner) overlayPath() string {
	return filepath.Join(r.dataDir, "managed-overlay.json")
}

func (r *Runner) loadOverlay() (managedOverlay, error) {
	var overlay managedOverlay

	payload, err := os.ReadFile(r.overlayPath())
	if err != nil {
		if os.IsNotExist(err) {
			return overlay, nil
		}
		return overlay, err
	}

	if err := json.Unmarshal(payload, &overlay); err != nil {
		return managedOverlay{}, err
	}
	return overlay, nil
}

func (r *Runner) saveOverlay(overlay managedOverlay) error {
	sort.Strings(overlay.HTTPPlugins)
	sort.Strings(overlay.StreamPlugins)

	payload, err := json.MarshalIndent(overlay, "", "  ")
	if err != nil {
		return err
	}
	return writeFileAtomic(r.overlayPath(), append(payload, '\n'))
}

func (r *Runner) recordPlugin(name string, stream bool, installed bool) {
	if name == "" {
		return
	}

	overlay, err := r.loadOverlay()
	if err != nil {
		log.Printf("读取受管覆盖失败: %v", err)
		return
	}

	list := &overlay.HTTPPlugins
	if stream {
		list = &overlay.StreamPlugins
	}

	if installed {
		*list = appendUnique(*list, name)
	} else {
		*list = removeValue(*list, name)
	}

	r.refreshOverlayHash(&overlay)
	if err := r.saveOverlay(overlay); err != nil {
		log.Printf("保存受管覆盖失败: %v", err)
	}
}

func (r *Runner) recordListeners(listeners []api.Listener) {
	overlay, err := r.loadOverlay()
	if err != nil {
		log.Printf("读取受管覆盖失败: %v", err)
		return
	}

	overlay.Listeners = listeners
	r.refreshOverlayHash(&overlay)
	if err := r.saveOverlay(overlay); err != nil {
		log.Printf("保存受管覆盖失败: %v", err)
	}
}

func (r *Runner) clearListeners() {
	overlay, err := r.loadOverlay()
	if err != nil {
		log.Printf("读取受管覆盖失败: %v", err)
		return
	}

	overlay.Listeners = nil
	r.refreshOverlayHash(&overlay)
	if err := r.saveOverlay(overlay); err != nil {
		log.Printf("保存受管覆盖失败: %v", err)
	}
}

func (r *Runner) refreshOverlayHash(overlay *managedOverlay) {
	manifest, err := r.runtime.Manifest()
	if err != nil || manifest.ConfigHash == "" {
		return
	}
	overlay.ConfigHash = manifest.ConfigHash
}

// syncOverlayPlugins 按运行时实际插件目录重建受管清单，用于回滚后校正记录。
func (r *Runner) syncOverlayPlugins() {
	manifest, err := r.runtime.Manifest()
	if err != nil {
		log.Printf("读取插件清单失败: %v", err)
		return
	}

	overlay, err := r.loadOverlay()
	if err != nil {
		log.Printf("读取受管覆盖失败: %v", err)
		return
	}

	overlay.HTTPPlugins = nil
	overlay.StreamPlugins = nil

	for _, plugin := range manifest.ManagedPlugins {
		if contains(plugin.Positions, "stream") {
			overlay.StreamPlugins = appendUnique(overlay.StreamPlugins, plugin.Name)
		} else {
			overlay.HTTPPlugins = appendUnique(overlay.HTTPPlugins, plugin.Name)
		}
	}

	overlay.ConfigHash = manifest.ConfigHash
	if err := r.saveOverlay(overlay); err != nil {
		log.Printf("保存受管覆盖失败: %v", err)
	}
}

// reconcileOverlay 在基础配置变化后重新应用代理维护的插件清单与四层监听。
// 只读实例不会声明 config.write，直接跳过。
func (r *Runner) reconcileOverlay() error {
	overlay, err := r.loadOverlay()
	if err != nil {
		return fmt.Errorf("读取受管覆盖失败: %w", err)
	}

	if overlay.ConfigHash == "" || len(overlay.Listeners) == 0 &&
		len(overlay.HTTPPlugins) == 0 && len(overlay.StreamPlugins) == 0 {
		return nil
	}

	manifest, err := r.runtime.Manifest()
	if err != nil {
		return err
	}

	if manifest.ConfigHash == "" || manifest.ConfigHash == overlay.ConfigHash {
		return nil
	}

	if manifest.FindAvailable(runtime.OperationConfigWrite) == nil {
		return nil
	}

	r.applyMu.Lock()
	defer r.applyMu.Unlock()

	configData, err := r.runtime.ReadConfig()
	if err != nil {
		return err
	}

	doc, err := apisixtpl.Parse(configData)
	if err != nil {
		return err
	}

	if len(overlay.HTTPPlugins) > 0 || len(overlay.StreamPlugins) > 0 {
		doc.EnsureExtraLuaPath(r.cfg.Executor.PluginsRoot + "/?.lua")
	}

	for _, name := range overlay.HTTPPlugins {
		doc.EnablePlugin(name, false, nil)
	}
	for _, name := range overlay.StreamPlugins {
		doc.EnablePlugin(name, true, nil)
	}
	if len(overlay.Listeners) > 0 {
		doc.SetStreamListeners(overlay.Listeners)
	}

	if err := r.runtime.WriteConfig(doc); err != nil {
		return err
	}
	if _, err := r.runtime.Restart(); err != nil {
		return err
	}

	if refreshed, refreshErr := r.runtime.Manifest(); refreshErr == nil {
		overlay.ConfigHash = refreshed.ConfigHash
	}
	if err := r.saveOverlay(overlay); err != nil {
		return err
	}

	log.Printf("基础配置已更新，受管插件与四层监听已重新应用。")
	return nil
}

func appendUnique(items []string, value string) []string {
	for _, item := range items {
		if item == value {
			return items
		}
	}
	return append(items, value)
}

func removeValue(items []string, value string) []string {
	result := items[:0]
	for _, item := range items {
		if item != value {
			result = append(result, item)
		}
	}
	return result
}
