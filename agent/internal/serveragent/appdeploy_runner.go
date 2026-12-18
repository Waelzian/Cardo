package serveragent

import (
	"context"
	"fmt"
	"runtime"
	"sync"
	"time"

	agentclient "cardo-agent/internal/client"
	"cardo-agent/internal/dockerapi"
	"cardo-agent/internal/serveragent/appdeploy"
)

// lockAppDeployment 串行化同一部署的变更操作，避免重复下发在 Agent 侧并发删建实例。
func (r *Runner) lockAppDeployment(deploymentID string) func() {
	r.appDeployMu.Lock()
	lock, ok := r.appDeployLocks[deploymentID]
	if !ok {
		lock = &sync.Mutex{}
		r.appDeployLocks[deploymentID] = lock
	}
	r.appDeployMu.Unlock()

	lock.Lock()
	return lock.Unlock
}

// ensureDocker 惰性建立 Docker Engine 连接；daemon 重启后下一次调用会重建。
func (r *Runner) ensureDocker(ctx context.Context) (*dockerapi.Client, error) {
	if runtime.GOOS != "linux" {
		return nil, fmt.Errorf("docker_unavailable: 只支持 Linux 节点")
	}

	r.dockerMu.Lock()
	defer r.dockerMu.Unlock()

	if r.docker != nil {
		pingCtx, cancel := context.WithTimeout(ctx, 2*time.Second)
		err := r.docker.Ping(pingCtx)
		cancel()
		if err == nil {
			return r.docker, nil
		}

		_ = r.docker.Close()
		r.docker = nil
	}

	client, err := dockerapi.New(r.cfg.DockerHost)
	if err != nil {
		return nil, err
	}

	pingCtx, cancel := context.WithTimeout(ctx, 3*time.Second)
	err = client.Ping(pingCtx)
	cancel()
	if err != nil {
		_ = client.Close()
		return nil, fmt.Errorf("docker_unavailable: %w", err)
	}

	r.docker = client
	return r.docker, nil
}

// ensureDockerExecutor 返回带 Docker 连接的执行器；容器运行时必须成功。
func (r *Runner) ensureDockerExecutor(ctx context.Context) (*appdeploy.Executor, error) {
	client, err := r.ensureDocker(ctx)
	if err != nil {
		return nil, err
	}

	return appdeploy.New(client, r.cfg.AppDataRoot, r.artifactSource(), r.cfg.FilesRoots), nil
}

// ensureExecutor 返回通用执行器：进程运行时不需要 Docker，容器操作缺少 Docker 时由执行器报错。
func (r *Runner) ensureExecutor(ctx context.Context) *appdeploy.Executor {
	var docker *dockerapi.Client
	if runtime.GOOS == "linux" {
		if client, err := r.ensureDocker(ctx); err == nil {
			docker = client
		}
	}

	return appdeploy.New(docker, r.cfg.AppDataRoot, r.artifactSource(), r.cfg.FilesRoots)
}

// artifactSource 惰性构建制品下载客户端；失败时返回 nil，由执行器给出明确错误。
func (r *Runner) artifactSource() appdeploy.ArtifactSource {
	r.artifactMu.Lock()
	defer r.artifactMu.Unlock()

	if r.artifactClient != nil {
		return r.artifactClient
	}

	client, err := agentclient.New(
		r.cfg.PanelURL,
		r.cfg.ServerCertSHA256,
		r.cfg.CertPath,
		r.cfg.KeyPath)
	if err != nil {
		return nil
	}

	r.artifactClient = client
	return r.artifactClient
}

func (r *Runner) appDeployCapable(ctx context.Context) bool {
	_, err := r.ensureDocker(ctx)
	return err == nil
}

// processDeployCapable 原生程序不依赖 Docker，Linux 与 Windows 均支持。
func (r *Runner) processDeployCapable() bool {
	return runtime.GOOS == "linux" || runtime.GOOS == "windows"
}

func (r *Runner) dockerFacts(ctx context.Context) (bool, string, string, string) {
	if runtime.GOOS != "linux" {
		return false, "", "", ""
	}

	client, err := r.ensureDocker(ctx)
	if err != nil {
		return false, "", "", ""
	}

	versionCtx, cancel := context.WithTimeout(ctx, 3*time.Second)
	defer cancel()

	version, err := client.ServerVersion(versionCtx)
	if err != nil {
		return false, "", "", ""
	}

	info, _ := client.Info(versionCtx)
	return true, version.Version, version.APIVersion, info.OSType
}
