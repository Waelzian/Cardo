package agent

import (
	"context"
	"encoding/json"
	"fmt"
	"log"
	"runtime"
	"strings"
	"time"

	"cardo-agent/internal/api"
	"cardo-agent/internal/client"
	"cardo-agent/internal/config"
	"cardo-agent/internal/pluginpkg"
	"cardo-agent/internal/podman"
)

const Version = "0.1.0"

type Runner struct {
	cfg      *config.Config
	client   *client.Client
	executor *podman.Executor
}

func New(cfg *config.Config, httpClient *client.Client, executor *podman.Executor) *Runner {
	return &Runner{cfg: cfg, client: httpClient, executor: executor}
}

func (r *Runner) Run(ctx context.Context) error {
	go r.heartbeatLoop(ctx)

	for {
		select {
		case <-ctx.Done():
			return ctx.Err()
		default:
		}

		var command *api.CommandEnvelope
		if err := r.client.PostJSON(ctx, "/agent/v1/commands/claim", api.ClaimRequest{WaitSeconds: 20}, &command); err != nil {
			log.Printf("领取命令失败: %v", err)
			time.Sleep(3 * time.Second)
			continue
		}
		if command == nil || command.ID == "" {
			continue
		}

		r.execute(ctx, *command)
	}
}

func (r *Runner) heartbeatLoop(ctx context.Context) {
	interval := time.Duration(r.cfg.HeartbeatSeconds) * time.Second
	if interval <= 0 {
		interval = 15 * time.Second
	}
	ticker := time.NewTicker(interval)
	defer ticker.Stop()

	for {
		if err := r.heartbeat(ctx); err != nil {
			log.Printf("心跳失败: %v", err)
		}
		select {
		case <-ctx.Done():
			return
		case <-ticker.C:
		}
	}
}

func (r *Runner) heartbeat(ctx context.Context) error {
	capabilities, err := r.executor.Capabilities()
	if err != nil {
		return err
	}

	raw, err := json.Marshal(capabilities)
	if err != nil {
		return err
	}

	var response api.HeartbeatResponse
	return r.client.PostJSON(ctx, "/agent/v1/heartbeat", api.HeartbeatRequest{
		AgentVersion:   Version,
		OS:             runtime.GOOS,
		Arch:           runtime.GOARCH,
		Capabilities:   raw,
		ManagedPlugins: rawField(raw, "managedPlugins"),
		StreamProxy:    rawField(raw, "streamProxy"),
		ConfigHash:     stringField(raw, "configHash"),
	}, &response)
}

func (r *Runner) execute(ctx context.Context, command api.CommandEnvelope) {
	log.Printf("执行命令 %s (%s)", command.ID, command.Kind)

	var steps []api.Step
	var err error

	switch command.Kind {
	case "plugin.install":
		steps, err = r.install(ctx, command)
	case "plugin.uninstall":
		steps, err = r.uninstall(command)
	case "plugin.rollback":
		var payload struct {
			PluginName string   `json:"pluginName"`
			Positions  []string `json:"positions"`
		}
		_ = json.Unmarshal(command.Payload, &payload)
		steps, err = r.executor.RollbackPlugin(payload.PluginName, contains(payload.Positions, "stream"))
	case "plugin.verify":
		var payload struct {
			PluginName string   `json:"pluginName"`
			Positions  []string `json:"positions"`
		}
		_ = json.Unmarshal(command.Payload, &payload)
		steps, err = r.executor.VerifyPlugin(payload.PluginName, contains(payload.Positions, "stream"))
	case "plugin.reload":
		steps, err = r.executor.Reload()
	case "stream.applyProfile":
		var payload api.StreamProfilePayload
		_ = json.Unmarshal(command.Payload, &payload)
		if payload.Action == "rollback" {
			steps, err = r.executor.RollbackStreamProfile()
		} else {
			steps, err = r.executor.ApplyStreamProfile(payload.Listeners)
		}
	case "stream.verify":
		if capabilities, capErr := r.executor.Capabilities(); capErr == nil {
			steps = []api.Step{{Stage: "verify", Status: "succeeded", Detail: mustJSON(capabilities)}}
		} else {
			err = capErr
		}
	case "status":
		capabilities, capErr := r.executor.Capabilities()
		if capErr != nil {
			err = capErr
		} else {
			steps = []api.Step{{Stage: "status", Status: "succeeded", Detail: mustJSON(capabilities)}}
		}
	default:
		err = fmt.Errorf("未知命令类型: %s", command.Kind)
	}

	result := api.CommandResult{Status: "succeeded", Result: map[string]any{"steps": steps}}
	if err != nil {
		result.Status = "failed"
		result.Error = err.Error()
		result.Result = map[string]any{"steps": steps}
	}

	for attempt := 0; attempt < 3; attempt++ {
		if reportErr := r.client.PostJSON(
			ctx,
			"/agent/v1/commands/"+command.ID+"/result",
			result,
			nil); reportErr == nil {
			return
		}
		time.Sleep(time.Duration(attempt+1) * time.Second)
	}
	log.Printf("命令 %s 结果回报失败: %v", command.ID, err)
}

func (r *Runner) install(ctx context.Context, command api.CommandEnvelope) ([]api.Step, error) {
	var payload api.InstallPayload
	if err := json.Unmarshal(command.Payload, &payload); err != nil {
		return nil, fmt.Errorf("解析安装参数失败: %w", err)
	}

	url := payload.ArchiveURL
	if !strings.Contains(url, "?") {
		url += "?commandId=" + command.ID
	} else {
		url += "&commandId=" + command.ID
	}

	archive, err := r.client.GetBytes(ctx, url)
	if err != nil {
		return nil, fmt.Errorf("下载插件包失败: %w", err)
	}

	var signature *pluginpkg.Signature
	if payload.Signature != nil {
		signature = &pluginpkg.Signature{
			Algorithm: "ed25519",
			KeyID:     payload.Signature.KeyID,
			PublicKey: payload.Signature.PublicKey,
			Value:     payload.Signature.Value,
		}
	}

	pkg, err := pluginpkg.Read(archive, payload.Sha256, signature, signature != nil)
	if err != nil {
		return nil, err
	}

	return r.executor.InstallPlugin(pkg, payload.KnownHTTPPlugins, payload.KnownStreamPlugins)
}

func (r *Runner) uninstall(command api.CommandEnvelope) ([]api.Step, error) {
	var payload struct {
		PluginName string   `json:"pluginName"`
		Positions  []string `json:"positions"`
	}
	if err := json.Unmarshal(command.Payload, &payload); err != nil {
		return nil, fmt.Errorf("解析卸载参数失败: %w", err)
	}
	return r.executor.UninstallPlugin(payload.PluginName, contains(payload.Positions, "stream"))
}

func rawField(raw []byte, name string) json.RawMessage {
	var value map[string]json.RawMessage
	if json.Unmarshal(raw, &value) != nil {
		return nil
	}
	return value[name]
}

func stringField(raw []byte, name string) string {
	var value map[string]any
	if json.Unmarshal(raw, &value) != nil {
		return ""
	}
	if text, ok := value[name].(string); ok {
		return text
	}
	return ""
}

func mustJSON(value any) json.RawMessage {
	data, _ := json.Marshal(value)
	return data
}

func contains(items []string, value string) bool {
	for _, item := range items {
		if item == value {
			return true
		}
	}
	return false
}
