package agent

import (
	"context"
	"encoding/json"
	"fmt"
	"strings"

	"cardo-agent/internal/api"
	"cardo-agent/internal/pluginpkg"
	agentruntime "cardo-agent/internal/runtime"
)

func isMutatingCommand(kind string) bool {
	switch kind {
	case "plugin.install", "plugin.uninstall", "plugin.rollback", "plugin.reload",
		"stream.applyProfile":
		return true
	default:
		return false
	}
}

func (r *Runner) execute(ctx context.Context, command api.CommandEnvelope) api.CommandResult {
	if ctx.Err() != nil {
		return api.CommandResult{Status: "canceled", Error: "命令已取消。", ErrorCode: "canceled"}
	}

	mutating := isMutatingCommand(command.Kind)
	if mutating {
		r.applyMu.Lock()
		defer r.applyMu.Unlock()
		if ctx.Err() != nil {
			return api.CommandResult{Status: "canceled", Error: "命令已取消。", ErrorCode: "canceled"}
		}
	}

	var steps []api.Step
	var err error

	switch command.Kind {
	case "plugin.install":
		var payload api.InstallPayload
		_ = json.Unmarshal(command.Payload, &payload)
		steps, err = r.install(ctx, command)
		if err == nil {
			r.recordPlugin(payload.PluginName, contains(payload.Positions, "stream"), true)
		}
	case "plugin.uninstall":
		var payload struct {
			PluginName string   `json:"pluginName"`
			Positions  []string `json:"positions"`
		}
		_ = json.Unmarshal(command.Payload, &payload)
		steps, err = r.uninstall(command)
		if err == nil {
			r.recordPlugin(payload.PluginName, contains(payload.Positions, "stream"), false)
		}
	case "plugin.rollback":
		var payload struct {
			PluginName string   `json:"pluginName"`
			Positions  []string `json:"positions"`
		}
		_ = json.Unmarshal(command.Payload, &payload)
		steps, err = r.runtime.RollbackPlugin(payload.PluginName, contains(payload.Positions, "stream"))
		if err == nil {
			r.syncOverlayPlugins()
		}
	case "plugin.verify":
		var payload struct {
			PluginName string   `json:"pluginName"`
			Positions  []string `json:"positions"`
		}
		_ = json.Unmarshal(command.Payload, &payload)
		steps, err = r.runtime.VerifyPlugin(payload.PluginName, contains(payload.Positions, "stream"))
	case "plugin.reload":
		steps, err = r.runtime.Reload()
	case "stream.applyProfile":
		var payload api.StreamProfilePayload
		_ = json.Unmarshal(command.Payload, &payload)
		if payload.Action == "rollback" {
			steps, err = r.runtime.RollbackStreamProfile()
			if err == nil {
				r.clearListeners()
			}
		} else {
			steps, err = r.runtime.ApplyStreamProfile(payload.Listeners)
			if err == nil {
				r.recordListeners(payload.Listeners)
			}
		}
	case "stream.verify":
		if manifest, capErr := r.runtime.Manifest(); capErr == nil {
			steps = []api.Step{{Stage: "verify", Status: "succeeded", Detail: mustJSON(manifest)}}
		} else {
			err = capErr
		}
	case "status":
		manifest, manifestErr := r.runtime.Manifest()
		if manifestErr != nil {
			err = manifestErr
		} else {
			steps = []api.Step{{Stage: "status", Status: "succeeded", Detail: mustJSON(manifest)}}
		}
	default:
		err = fmt.Errorf("未知命令类型: %s", command.Kind)
	}

	result := api.CommandResult{Status: "succeeded", Result: map[string]any{"steps": steps}}
	if err != nil {
		if ctx.Err() != nil {
			result.Status = "canceled"
			result.Error = "命令已取消。"
			result.ErrorCode = "canceled"
			result.Result = map[string]any{"steps": steps}
		} else {
			result.Status = "failed"
			result.Error = err.Error()
			result.ErrorCode = agentruntime.Code(err)
			result.Result = map[string]any{"steps": steps}
			r.setLastFailureCode(result.ErrorCode, err)
		}
	} else {
		r.clearLastFailure()
	}
	return result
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
	if err := ctx.Err(); err != nil {
		return nil, err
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
	return r.runtime.InstallPlugin(pkg, payload.KnownHTTPPlugins, payload.KnownStreamPlugins)
}

func (r *Runner) uninstall(command api.CommandEnvelope) ([]api.Step, error) {
	var payload struct {
		PluginName string   `json:"pluginName"`
		Positions  []string `json:"positions"`
	}
	if err := json.Unmarshal(command.Payload, &payload); err != nil {
		return nil, fmt.Errorf("解析卸载参数失败: %w", err)
	}
	return r.runtime.UninstallPlugin(payload.PluginName, contains(payload.Positions, "stream"))
}
