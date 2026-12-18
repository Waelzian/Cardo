package appdeploy

import (
	"context"
	"fmt"
	"os"
	"path/filepath"
	"strings"
)

const (
	keepRevisions = 3
	artifactMark  = ".cardo-artifact-ok"
)

// applyProcesses 下载制品、落盘配置并注册/启动本机守护单元。
// 制品按 sha256 缓存：同一 sha 的修订共享目录，回滚只切换 current 软链，无需重新下载。
func (e *Executor) applyProcesses(ctx context.Context, plan *Plan, rec *recorder) error {
	if len(plan.Processes) == 0 {
		return fmt.Errorf("plan_invalid: process 运行时缺少 processes")
	}

	root := filepath.Join(e.dataRoot, plan.DeploymentID)
	logDir := filepath.Join(root, "logs")

	step := rec.start("process/prepare")
	if err := os.MkdirAll(logDir, 0o755); err != nil {
		rec.finish(step, "failed", err.Error())
		return fmt.Errorf("创建日志目录失败: %w", err)
	}

	// 在停止旧实例前完成所有新制品的下载与校验，避免下载/校验失败把现有进程停掉。
	for _, process := range plan.Processes {
		artifactURL, sha, err := selectArtifact(process)
		if err != nil {
			rec.finish(step, "failed", err.Error())
			return err
		}
		artifactDir := filepath.Join(root, "bin", process.Alias, cacheKey(process, sha))
		if err := e.ensureArtifact(ctx, artifactURL, sha, artifactDir); err != nil {
			rec.finish(step, "failed", err.Error())
			return err
		}
	}

	if previous, err := loadMeta(e.dataRoot, plan.DeploymentID); err == nil {
		for _, item := range previous.Processes {
			_ = stopUnit(ctx, item.Unit)
			_ = removeUnit(ctx, item.Unit)
		}
	}

	metas := make([]processMeta, 0, len(plan.Processes))
	for _, process := range plan.Processes {
		prepared, err := e.prepareProcess(ctx, root, logDir, process)
		if err != nil {
			rec.finish(step, "failed", err.Error())
			return err
		}
		metas = append(metas, prepared)
	}

	meta := &deploymentMeta{
		DeploymentID: plan.DeploymentID,
		RevisionID:   plan.RevisionID,
		Runtime:      processRuntime,
		Processes:    metas,
	}
	if err := saveMeta(e.dataRoot, meta); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("process/install")
	for _, item := range metas {
		if err := installUnit(ctx, item); err != nil {
			rec.finish(step, "failed", fmt.Sprintf("%s: %v", item.Name, err))
			return err
		}
		if err := writeLogRotation(item); err != nil {
			rec.finish(step, "failed", fmt.Sprintf("%s: %v", item.Name, err))
			return err
		}
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("process/start")
	for _, item := range metas {
		if err := startUnit(ctx, item.Unit); err != nil {
			rec.finish(step, "failed", fmt.Sprintf("%s: %v", item.Name, err))
			return err
		}
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("health")
	if err := waitProcessHealth(ctx, metas); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("inspect")
	if _, err := e.inspectProcesses(ctx, plan.DeploymentID); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")
	return nil
}

// prepareProcess 选择架构制品、落盘并切换 current 软链，返回守护单元元数据。
func (e *Executor) prepareProcess(
	ctx context.Context,
	root, logDir string,
	process Process,
) (processMeta, error) {
	meta := processMeta{
		Name:            process.Name,
		Alias:           process.Alias,
		Unit:            process.Unit,
		Args:            process.Args,
		EnvFile:         filepath.Join(root, process.Unit+".env"),
		LogDir:          logDir,
		RestartPolicy:   process.RestartPolicy,
		EnableOnBoot:    process.EnableOnBoot,
		KillSignal:      process.KillSignal,
		TimeoutStopSec:  process.TimeoutStopSeconds,
		RestartDelaySec: process.RestartDelaySeconds,
		After:           process.After,
		Requires:        process.Requires,
		ExecReload:      process.ExecReload,
		CPUQuota:        process.CPUQuota,
		MemoryMax:       process.MemoryMax,
		MemoryHigh:      process.MemoryHigh,
		TasksMax:        process.TasksMax,
		LimitNOFILE:     process.LimitNOFILE,
		NoNewPrivileges: process.NoNewPrivileges,
		ProtectSystem:   process.ProtectSystem,
		ReadWritePaths:  process.ReadWritePaths,
		DataDirs:        process.DataDirs,
		LogMode:         normalizeLogMode(process.LogMode),
		LogMaxSizeMB:    process.LogMaxSizeMB,
		LogMaxFiles:     process.LogMaxFiles,
		HealthCheck:     process.HealthCheck,
	}

	if meta.Unit == "" {
		return meta, fmt.Errorf("plan_invalid: 进程 %s 缺少守护单元名", process.Name)
	}

	if meta.TimeoutStopSec <= 0 {
		meta.TimeoutStopSec = 20
	}
	if meta.RestartDelaySec <= 0 {
		meta.RestartDelaySec = 5
	}

	aliasRoot := filepath.Join(root, "bin", process.Alias)
	if err := os.MkdirAll(aliasRoot, 0o755); err != nil {
		return meta, fmt.Errorf("创建制品目录失败: %w", err)
	}

	artifactURL, sha, err := selectArtifact(process)
	if err != nil {
		return meta, err
	}
	artifactDir := filepath.Join(aliasRoot, cacheKey(process, sha))

	if err := e.ensureArtifact(ctx, artifactURL, sha, artifactDir); err != nil {
		return meta, err
	}

	relExe, err := resolveRelativeExecutable(process, artifactDir)
	if err != nil {
		return meta, err
	}

	currentLink := filepath.Join(aliasRoot, "current")
	if err := switchCurrent(currentLink, artifactDir); err != nil {
		return meta, err
	}

	meta.BinRoot = aliasRoot
	meta.CurrentLink = currentLink
	meta.RelExe = relExe
	if filepath.IsAbs(relExe) {
		// 绝对命令不受 current 软链切换影响。
		meta.Exe = relExe
	} else {
		meta.Exe = filepath.Join(currentLink, relExe)
	}

	workDir := currentLink
	if strings.TrimSpace(process.WorkingDir) != "" {
		if filepath.IsAbs(process.WorkingDir) {
			workDir = filepath.Clean(process.WorkingDir)
		} else {
			joined, err := safeJoin(currentLink, process.WorkingDir)
			if err != nil {
				return meta, err
			}
			workDir = joined
		}
	}

	if err := os.MkdirAll(workDir, 0o755); err != nil {
		return meta, fmt.Errorf("创建工作目录失败: %w", err)
	}
	meta.WorkDir = workDir

	for _, file := range process.Files {
		if err := writeProcessFile(workDir, file); err != nil {
			return meta, err
		}
	}

	for _, name := range process.DataDirs {
		dir := filepath.Join(root, "data", name)
		if err := os.MkdirAll(dir, 0o750); err != nil {
			return meta, fmt.Errorf("创建持久化目录失败: %w", err)
		}
		if err := chownToUser(dir, process.User); err != nil {
			return meta, err
		}
	}

	if meta.LogMode == "file" {
		meta.LogFile = filepath.Join(logDir, process.Alias+".log")
		if err := touchFile(meta.LogFile); err != nil {
			return meta, err
		}
		_ = chownToUser(meta.LogFile, process.User)
	}

	if err := writeEnvFile(meta.EnvFile, process.Env); err != nil {
		return meta, err
	}

	pruneRevisions(aliasRoot, artifactDir)

	return meta, nil
}
