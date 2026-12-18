package appdeploy

import (
	"context"
	"fmt"
	"io"
	"os"
	"os/user"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"
	"time"
)

// 修订保留、数据目录属主、日志轮转与守护单元生命周期。

// pruneRevisions 保留最近 keepRevisions 个制品目录，避免磁盘无限增长。
func pruneRevisions(aliasRoot, current string) {
	entries, err := os.ReadDir(aliasRoot)
	if err != nil {
		return
	}

	type candidate struct {
		path string
		mod  time.Time
	}

	candidates := make([]candidate, 0, len(entries))
	for _, entry := range entries {
		if !entry.IsDir() {
			continue
		}

		path := filepath.Join(aliasRoot, entry.Name())
		if path == current {
			continue
		}

		info, err := entry.Info()
		if err != nil {
			continue
		}
		candidates = append(candidates, candidate{path: path, mod: info.ModTime()})
	}

	if len(candidates) <= keepRevisions-1 {
		return
	}

	// 最旧优先删除。
	for i := 0; i < len(candidates); i++ {
		for j := i + 1; j < len(candidates); j++ {
			if candidates[j].mod.Before(candidates[i].mod) {
				candidates[i], candidates[j] = candidates[j], candidates[i]
			}
		}
	}

	for i := 0; i < len(candidates)-(keepRevisions-1); i++ {
		_ = os.RemoveAll(candidates[i].path)
	}
}

func normalizeLogMode(mode string) string {
	if mode == "file" {
		return "file"
	}
	return "journal"
}

func touchFile(path string) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return fmt.Errorf("创建日志目录失败: %w", err)
	}

	file, err := os.OpenFile(path, os.O_CREATE|os.O_APPEND|os.O_WRONLY, 0o640)
	if err != nil {
		return fmt.Errorf("创建日志文件失败: %w", err)
	}
	return file.Close()
}

// chownToUser 把持久化目录交给运行用户；无法解析用户时不阻断部署。
func chownToUser(path, username string) error {
	if runtime.GOOS == "windows" || strings.TrimSpace(username) == "" {
		return nil
	}

	entry, err := user.Lookup(username)
	if err != nil {
		return nil
	}

	uid, err := strconv.Atoi(entry.Uid)
	if err != nil {
		return nil
	}
	gid, err := strconv.Atoi(entry.Gid)
	if err != nil {
		return nil
	}

	if err := os.Chown(path, uid, gid); err != nil {
		return fmt.Errorf("设置目录属主失败: %w", err)
	}
	return nil
}

// writeLogRotation 为文件日志写入 logrotate 配置；journal 模式无操作。
func writeLogRotation(item processMeta) error {
	if item.LogMode != "file" || item.LogFile == "" {
		return nil
	}

	if runtime.GOOS == "windows" {
		return nil
	}

	size := item.LogMaxSizeMB
	if size <= 0 {
		size = 50
	}
	rotate := item.LogMaxFiles
	if rotate <= 0 {
		rotate = 3
	}

	content := fmt.Sprintf(`%s {
    size %dM
    rotate %d
    copytruncate
    missingok
    notifempty
    compress
}
`, item.LogFile, size, rotate)

	path := filepath.Join("/etc/logrotate.d", "cardo-"+item.Unit)
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return fmt.Errorf("创建 logrotate 目录失败: %w", err)
	}
	if err := os.WriteFile(path, []byte(content), 0o644); err != nil {
		return fmt.Errorf("写入日志轮转配置失败: %w", err)
	}
	return nil
}

func writeProcessFile(workDir string, file ProcessFile) error {
	target, err := safeJoin(workDir, file.Path)
	if err != nil {
		return err
	}

	if err := os.MkdirAll(filepath.Dir(target), 0o755); err != nil {
		return fmt.Errorf("创建文件目录失败: %w", err)
	}

	mode := os.FileMode(file.Mode)
	if file.Mode == 0 {
		mode = 0o644
	}

	if err := os.WriteFile(target, []byte(file.Content), mode); err != nil {
		return fmt.Errorf("写入配置文件失败: %w", err)
	}

	return os.Chmod(target, mode)
}

// writeEnvFile 使用 systemd EnvironmentFile 语法；Windows shim 复用同一解析规则。
func writeEnvFile(path string, env map[string]string) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		return fmt.Errorf("创建环境文件目录失败: %w", err)
	}

	var builder strings.Builder
	for key, value := range env {
		escaped := strings.NewReplacer(`\`, `\\`, `"`, `\"`, "\n", `\n`).Replace(value)
		fmt.Fprintf(&builder, "%s=\"%s\"\n", key, escaped)
	}

	if err := os.WriteFile(path, []byte(builder.String()), 0o600); err != nil {
		return fmt.Errorf("写入环境文件失败: %w", err)
	}

	return nil
}

func (e *Executor) removeProcesses(ctx context.Context, deploymentID string, purgeVolumes bool) (Result, error) {
	rec := &recorder{}
	meta, err := loadMeta(e.dataRoot, deploymentID)
	if err != nil {
		return Result{Steps: rec.steps}, fmt.Errorf("未找到原生程序部署记录: %w", err)
	}

	step := rec.start("process/stop")
	for _, item := range meta.Processes {
		if stopErr := stopUnit(ctx, item.Unit); stopErr != nil {
			rec.finish(step, "failed", stopErr.Error())
			return Result{Steps: rec.steps}, stopErr
		}
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("process/remove")
	for _, item := range meta.Processes {
		if removeErr := removeUnit(ctx, item.Unit); removeErr != nil {
			rec.finish(step, "failed", removeErr.Error())
			return Result{Steps: rec.steps}, removeErr
		}
		removeLogRotation(item)
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("files")
	root := filepath.Join(e.dataRoot, deploymentID)
	if purgeVolumes {
		if err := os.RemoveAll(root); err != nil {
			rec.finish(step, "failed", err.Error())
			return Result{Steps: rec.steps}, err
		}
	} else {
		entries, readErr := os.ReadDir(root)
		if readErr != nil && !os.IsNotExist(readErr) {
			rec.finish(step, "failed", readErr.Error())
			return Result{Steps: rec.steps}, readErr
		}
		for _, entry := range entries {
			if entry.Name() == "data" {
				continue
			}
			if err := os.RemoveAll(filepath.Join(root, entry.Name())); err != nil {
				rec.finish(step, "failed", err.Error())
				return Result{Steps: rec.steps}, err
			}
		}
	}
	rec.finish(step, "succeeded", "")

	return Result{Steps: rec.steps}, nil
}

func removeLogRotation(item processMeta) {
	if runtime.GOOS == "windows" {
		return
	}
	_ = os.Remove(filepath.Join("/etc/logrotate.d", "cardo-"+item.Unit))
}

func (e *Executor) stopProcesses(ctx context.Context, deploymentID string) (Result, error) {
	return e.processAction(ctx, deploymentID, "process/stop", stopUnit)
}

func (e *Executor) startProcesses(ctx context.Context, deploymentID string) (Result, error) {
	return e.processAction(ctx, deploymentID, "process/start", startUnit)
}

func (e *Executor) processAction(
	ctx context.Context,
	deploymentID, phase string,
	action func(context.Context, string) error,
) (Result, error) {
	rec := &recorder{}
	meta, err := loadMeta(e.dataRoot, deploymentID)
	if err != nil {
		return Result{Steps: rec.steps}, fmt.Errorf("未找到原生程序部署记录: %w", err)
	}

	step := rec.start(phase)
	for _, item := range meta.Processes {
		if err := action(ctx, item.Unit); err != nil {
			rec.finish(step, "failed", fmt.Sprintf("%s: %v", item.Name, err))
			states, _ := e.processStates(ctx, meta)
			return Result{Containers: states, Steps: rec.steps}, err
		}
	}
	rec.finish(step, "succeeded", "")

	states, err := e.processStates(ctx, meta)
	return Result{Containers: states, Steps: rec.steps}, err
}

func (e *Executor) inspectProcesses(ctx context.Context, deploymentID string) (Result, error) {
	meta, err := loadMeta(e.dataRoot, deploymentID)
	if err != nil {
		return Result{}, fmt.Errorf("未找到原生程序部署记录: %w", err)
	}

	states, err := e.processStates(ctx, meta)
	return Result{Containers: states}, err
}

func (e *Executor) processStates(ctx context.Context, meta *deploymentMeta) ([]ContainerState, error) {
	states := make([]ContainerState, 0, len(meta.Processes))
	for _, item := range meta.Processes {
		state := ContainerState{
			Name:   item.Unit,
			ID:     item.Unit,
			Image:  item.Exe,
			Health: "none",
		}

		running, startedAt, err := unitStatus(ctx, item.Unit)
		if err != nil {
			state.State = "exited"
		} else if running {
			state.State = "running"
			state.StartedAt = startedAt
			state.Health = probeHealth(ctx, item)
		} else {
			state.State = "exited"
		}

		states = append(states, state)
	}

	return states, nil
}

// ProcessLogs 按守护单元读取日志；未匹配到原生程序部署时返回 matched=false。
func (e *Executor) ProcessLogs(
	ctx context.Context,
	unit string,
	tail int,
) (io.ReadCloser, bool, error) {
	_, process := findProcessByUnit(e.dataRoot, unit)
	if process == nil {
		return nil, false, nil
	}

	reader, err := openUnitLogs(ctx, *process, tail)
	return reader, true, err
}
