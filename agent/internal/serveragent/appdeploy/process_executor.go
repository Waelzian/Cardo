package appdeploy

import (
	"context"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"time"
)

// applyProcesses 下载制品、落盘配置并注册/启动本机守护单元。
func (e *Executor) applyProcesses(ctx context.Context, plan *Plan, rec *recorder) error {
	if len(plan.Processes) == 0 {
		return fmt.Errorf("plan_invalid: process 运行时缺少 processes")
	}

	root := filepath.Join(e.dataRoot, plan.DeploymentID)
	binDir := filepath.Join(root, "bin", plan.RevisionID)
	logDir := filepath.Join(root, "logs")

	step := rec.start("process/prepare")
	if err := os.MkdirAll(binDir, 0o755); err != nil {
		rec.finish(step, "failed", err.Error())
		return fmt.Errorf("创建制品目录失败: %w", err)
	}
	if err := os.MkdirAll(logDir, 0o755); err != nil {
		rec.finish(step, "failed", err.Error())
		return fmt.Errorf("创建日志目录失败: %w", err)
	}

	if previous, err := loadMeta(e.dataRoot, plan.DeploymentID); err == nil {
		for _, item := range previous.Processes {
			_ = stopUnit(ctx, item.Unit)
			_ = removeUnit(ctx, item.Unit)
		}
	}

	// 旧修订的制品不再保留；日志目录跨修订保留，便于排障。
	_ = os.RemoveAll(filepath.Join(root, "bin"))
	if err := os.MkdirAll(binDir, 0o755); err != nil {
		rec.finish(step, "failed", err.Error())
		return fmt.Errorf("重置制品目录失败: %w", err)
	}

	metas := make([]processMeta, 0, len(plan.Processes))
	for _, process := range plan.Processes {
		prepared, err := e.prepareProcess(ctx, root, binDir, logDir, process)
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

	step = rec.start("inspect")
	if _, err := e.inspectProcesses(ctx, plan.DeploymentID); err != nil {
		rec.finish(step, "failed", err.Error())
		return err
	}
	rec.finish(step, "succeeded", "")
	return nil
}

// prepareProcess 拉取制品、解压、写入配置文件与环境文件，返回守护单元元数据。
func (e *Executor) prepareProcess(
	ctx context.Context,
	root, binDir, logDir string,
	process Process,
) (processMeta, error) {
	meta := processMeta{
		Name:          process.Name,
		Alias:         process.Alias,
		Unit:          process.Unit,
		Args:          process.Args,
		EnvFile:       filepath.Join(root, process.Unit+".env"),
		LogDir:        logDir,
		RestartPolicy: process.RestartPolicy,
		HealthCheck:   process.HealthCheck,
	}

	if meta.Unit == "" {
		return meta, fmt.Errorf("plan_invalid: 进程 %s 缺少守护单元名", process.Name)
	}

	// 每个进程独立制品目录，避免多组件同名文件或解压内容互相覆盖。
	artifactDir := filepath.Join(binDir, process.Alias)
	if err := os.MkdirAll(artifactDir, 0o755); err != nil {
		return meta, fmt.Errorf("创建制品目录失败: %w", err)
	}

	var artifactExe string
	if strings.TrimSpace(process.ArtifactURL) != "" {
		artifact, err := downloadArtifact(ctx, e.source, process.ArtifactURL, process.Sha256, artifactDir)
		if err != nil {
			return meta, err
		}

		artifactExe, err = unpackArtifact(artifact)
		if err != nil {
			return meta, err
		}
	}

	workDir := artifactDir
	if strings.TrimSpace(process.WorkingDir) != "" {
		if filepath.IsAbs(process.WorkingDir) {
			workDir = filepath.Clean(process.WorkingDir)
		} else {
			joined, err := safeJoin(artifactDir, process.WorkingDir)
			if err != nil {
				return meta, err
			}
			workDir = joined
		}
	}

	if err := os.MkdirAll(workDir, 0o755); err != nil {
		return meta, fmt.Errorf("创建工作目录失败: %w", err)
	}

	exe, err := resolveExecutable(process.Command, workDir, artifactExe)
	if err != nil {
		return meta, err
	}

	info, err := os.Stat(exe)
	if err != nil || info.IsDir() {
		return meta, fmt.Errorf("启动命令不可执行: %s", exe)
	}

	for _, file := range process.Files {
		if err := writeProcessFile(workDir, file); err != nil {
			return meta, err
		}
	}

	if err := writeEnvFile(meta.EnvFile, process.Env); err != nil {
		return meta, err
	}

	meta.Exe = exe
	meta.WorkingDir = workDir
	meta.User = process.User
	return meta, nil
}

func resolveExecutable(command, workDir, artifactExe string) (string, error) {
	command = strings.TrimSpace(command)
	if command == "" {
		if artifactExe == "" {
			return "", fmt.Errorf("process_invalid: 未提供启动命令，制品也不是可执行文件")
		}
		return artifactExe, nil
	}

	if filepath.IsAbs(command) {
		return filepath.Clean(command), nil
	}

	candidate := filepath.Join(workDir, command)
	if strings.ContainsAny(command, `/\`) {
		return candidate, nil
	}

	if _, err := os.Stat(candidate); err == nil {
		return candidate, nil
	}

	if artifactExe != "" {
		return artifactExe, nil
	}

	return candidate, nil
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

func (e *Executor) removeProcesses(ctx context.Context, deploymentID string) (Result, error) {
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
	}
	rec.finish(step, "succeeded", "")

	step = rec.start("files")
	if err := os.RemoveAll(filepath.Join(e.dataRoot, deploymentID)); err != nil {
		rec.finish(step, "failed", err.Error())
		return Result{Steps: rec.steps}, err
	}
	rec.finish(step, "succeeded", "")

	return Result{Steps: rec.steps}, nil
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
			state.Health = healthStatus(ctx, item)
		} else {
			state.State = "exited"
		}

		states = append(states, state)
	}

	return states, nil
}

func healthStatus(ctx context.Context, item processMeta) string {
	if item.HealthCheck == nil || len(item.HealthCheck.Command) == 0 {
		return "none"
	}

	timeout := time.Duration(item.HealthCheck.TimeoutSeconds) * time.Second
	if timeout <= 0 {
		timeout = 3 * time.Second
	}

	checkCtx, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()

	command := exec.CommandContext(checkCtx, item.HealthCheck.Command[0], item.HealthCheck.Command[1:]...)
	command.Dir = item.WorkingDir
	if err := command.Run(); err != nil {
		return "unhealthy"
	}

	return "healthy"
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
