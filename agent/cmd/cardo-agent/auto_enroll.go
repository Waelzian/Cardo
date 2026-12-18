package main

import (
	"errors"
	"fmt"
	"os"
	"strings"

	"cardo-agent/internal/config"
)

func maybeAutoEnroll(dataDir, configPath string, flagEnabled bool) error {
	if !flagEnabled && !isTruthyEnv(os.Getenv("CARDO_AUTO_ENROLL")) {
		return nil
	}

	if _, err := os.Stat(configPath); err == nil {
		return nil
	} else if !errors.Is(err, os.ErrNotExist) {
		return fmt.Errorf("检查配置文件状态失败: %w", err)
	}

	panelURL := strings.TrimSpace(os.Getenv("CARDO_PANEL_URL"))
	token := strings.TrimSpace(os.Getenv("CARDO_ENROLL_TOKEN"))
	name := strings.TrimSpace(os.Getenv("CARDO_AGENT_NAME"))
	role := firstNonEmpty(strings.TrimSpace(os.Getenv("CARDO_ROLE")), config.RoleGateway)
	runtimeKind := firstNonEmpty(strings.TrimSpace(os.Getenv("CARDO_RUNTIME")), "container.docker")
	containerName := strings.TrimSpace(os.Getenv("CARDO_CONTAINER"))
	portRange := strings.TrimSpace(os.Getenv("CARDO_STREAM_PORT_RANGE"))
	fingerprint := strings.TrimSpace(os.Getenv("CARDO_SERVER_CERT_SHA256"))
	instanceID := strings.TrimSpace(os.Getenv("CARDO_GATEWAY_INSTANCE_ID"))

	if panelURL == "" || token == "" {
		return fmt.Errorf("自动入网缺少 CARDO_PANEL_URL 或 CARDO_ENROLL_TOKEN")
	}

	args := []string{
		"--role", role,
		"--panel", panelURL,
		"--token", token,
		"--data-dir", dataDir,
	}
	if name != "" {
		args = append(args, "--name", name)
	}
	if fingerprint != "" {
		args = append(args, "--server-cert-sha256", fingerprint)
	}
	if role == config.RoleGateway {
		args = append(args, "--runtime", runtimeKind)
		if containerName != "" {
			args = append(args, "--container", containerName)
		}
		if portRange != "" {
			args = append(args, "--stream-port-range", portRange)
		}
		if instanceID != "" {
			args = append(args, "--instance", instanceID)
		}
	}

	return enroll(args)
}

func isTruthyEnv(value string) bool {
	switch strings.ToLower(strings.TrimSpace(value)) {
	case "1", "true", "yes", "on":
		return true
	default:
		return false
	}
}
