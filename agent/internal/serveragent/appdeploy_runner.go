package serveragent

import (
	"context"
	"fmt"
	"runtime"
	"time"

	"cardo-agent/internal/dockerapi"
	"cardo-agent/internal/serveragent/appdeploy"
)

// ensureDocker 惰性建立 Docker Engine 连接；daemon 重启后下一次调用会重建。
func (r *Runner) ensureDocker(ctx context.Context) (*dockerapi.Client, *appdeploy.Executor, error) {
	if runtime.GOOS != "linux" {
		return nil, nil, fmt.Errorf("app_deploy_unsupported: 只支持 Linux 节点")
	}

	r.dockerMu.Lock()
	defer r.dockerMu.Unlock()

	if r.docker != nil {
		pingCtx, cancel := context.WithTimeout(ctx, 2*time.Second)
		err := r.docker.Ping(pingCtx)
		cancel()
		if err == nil {
			return r.docker, r.appDeploy, nil
		}

		_ = r.docker.Close()
		r.docker = nil
		r.appDeploy = nil
	}

	client, err := dockerapi.New(r.cfg.DockerHost)
	if err != nil {
		return nil, nil, err
	}

	pingCtx, cancel := context.WithTimeout(ctx, 3*time.Second)
	err = client.Ping(pingCtx)
	cancel()
	if err != nil {
		_ = client.Close()
		return nil, nil, fmt.Errorf("docker_unavailable: %w", err)
	}

	r.docker = client
	r.appDeploy = appdeploy.New(client, r.cfg.AppDataRoot)
	return r.docker, r.appDeploy, nil
}

func (r *Runner) appDeployCapable(ctx context.Context) bool {
	_, _, err := r.ensureDocker(ctx)
	return err == nil
}

func (r *Runner) dockerFacts(ctx context.Context) (bool, string, string, string) {
	if runtime.GOOS != "linux" {
		return false, "", "", ""
	}

	client, _, err := r.ensureDocker(ctx)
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
