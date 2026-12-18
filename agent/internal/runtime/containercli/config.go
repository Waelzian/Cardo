package containercli

import (
	"context"
	"os"
	"path/filepath"
	"sort"
	"strings"
	"time"

	"cardo-agent/internal/apisixtpl"
	"cardo-agent/internal/runtime"
)

// ReadConfig 从容器内复制 config.yaml；不直接假设宿主路径。
func (e *Executor) ReadConfig() ([]byte, error) {
	temp, err := os.CreateTemp(e.dataDir, "config-*.yaml")
	if err != nil {
		return nil, err
	}
	path := temp.Name()
	_ = temp.Close()
	defer os.Remove(path)

	if err := e.copyFromContainer(e.opts.ConfigPath, path); err != nil {
		return nil, runtime.NewReason(
			"config_read_failed",
			"读取容器内配置失败。",
			map[string]any{"path": e.opts.ConfigPath, "reason": err.Error()})
	}
	return os.ReadFile(path)
}

// WriteConfig 写回 config.yaml；只读挂载必须先返回 config_read_only。
func (e *Executor) WriteConfig(ctx context.Context, doc *apisixtpl.Document) error {
	if !e.writableFile(e.opts.ConfigPath) {
		return runtime.NewReason(
			"config_read_only",
			"配置目录只读，无法改写 config.yaml。",
			map[string]any{"path": e.opts.ConfigPath})
	}

	data, err := doc.Bytes()
	if err != nil {
		return err
	}

	if ctx.Err() != nil {
		return ctx.Err()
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

	if err := e.copyToContainerCtx(ctx, path, e.opts.ConfigPath); err != nil {
		return runtime.NewReason(
			"config_write_failed",
			"写回容器内配置失败。",
			map[string]any{"path": e.opts.ConfigPath, "reason": err.Error()})
	}
	return nil
}

func (e *Executor) backupConfig(ctx context.Context) (string, error) {
	root := filepath.Join(e.dataDir, "backups")
	if err := os.MkdirAll(root, 0o700); err != nil {
		return "", err
	}
	dir := filepath.Join(root, "config-"+time.Now().Format("20060102-150405.000000"))
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return "", err
	}
	if err := e.copyFromContainerCtx(ctx, e.opts.ConfigPath, filepath.Join(dir, "config.yaml")); err != nil {
		return "", err
	}
	return dir, nil
}

func (e *Executor) restoreConfigBackup(ctx context.Context, dir string) error {
	return e.copyToContainerCtx(ctx, filepath.Join(dir, "config.yaml"), e.opts.ConfigPath)
}

func (e *Executor) restoreLatestConfig(ctx context.Context) error {
	dir, err := e.latestBackup()
	if err != nil {
		return err
	}
	return e.restoreConfigBackup(ctx, dir)
}

func (e *Executor) latestBackup() (string, error) {
	root := filepath.Join(e.dataDir, "backups")
	entries, err := os.ReadDir(root)
	if err != nil {
		return "", runtime.NewReason("backup_missing", "没有可用的配置备份。", nil)
	}

	var names []string
	for _, entry := range entries {
		if entry.IsDir() && !strings.HasPrefix(entry.Name(), "plugin-") {
			names = append(names, entry.Name())
		}
	}
	if len(names) == 0 {
		return "", runtime.NewReason("backup_missing", "没有可用的配置备份。", nil)
	}

	sort.Strings(names)
	return filepath.Join(root, names[len(names)-1]), nil
}
