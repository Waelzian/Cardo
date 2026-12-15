package serveragent

import "context"

// probeCapabilities 只广告实际可用的能力；不可用项由控制面据此禁用入口并展示原因。
func probeCapabilities(ctx context.Context, dockerAvailable bool) []string {
	caps := []string{
		"telemetry", "certificate-renew", "session-control", "inventory", "terminal", "files", "bulk",
	}

	if processesAvailable() {
		caps = append(caps, "processes")
	}
	if systemdAvailable(ctx) {
		caps = append(caps, "systemd")
	}
	if cronAvailable() {
		caps = append(caps, "cron")
	}
	if logFollowAvailable() {
		caps = append(caps, "log-follow")
	}
	if dockerAvailable {
		caps = append(caps, "container-ops", "app-deploy")
	}
	if processDeployAvailable() {
		caps = append(caps, "process-deploy")
	}

	return caps
}
