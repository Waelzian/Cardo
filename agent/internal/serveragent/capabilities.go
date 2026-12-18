package serveragent

import (
	"context"
	"encoding/json"
	"runtime"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const capabilitySchemaVersion = 1

type capabilityStatus struct {
	name         string
	version      int32
	available    bool
	reasonCode   string
	reasonDetail string
	facts        map[string]any
}

func platformReason(supported, available bool, unavailableDetail string) (string, string) {
	if available {
		return "", ""
	}
	if !supported {
		return "unsupported", "当前平台不支持该能力"
	}
	return "runtime_unavailable", unavailableDetail
}

func collectCapabilityStatuses(ctx context.Context, dockerAvailable bool) []capabilityStatus {
	terminalOK := terminalAvailable()
	terminalReason, terminalDetail := "", ""
	if !terminalOK {
		terminalReason = "runtime_unavailable"
		terminalDetail = "当前环境不支持 PTY/ConPTY"
	}

	statuses := []capabilityStatus{
		{name: "telemetry", version: 1, available: true},
		{name: "certificate-renew", version: 1, available: true},
		{name: "session-control", version: 1, available: true},
		{name: "inventory", version: 1, available: true},
		{name: "terminal", version: 1, available: terminalOK, reasonCode: terminalReason, reasonDetail: terminalDetail},
		{name: "bulk", version: 1, available: true},
	}

	filesAvailable := hasAllowedRoots()
	filesReason, filesDetail := "", ""
	if !filesAvailable {
		filesReason = "not_configured"
		filesDetail = "未配置文件根目录白名单（filesRoots / CARDO_FILES_ROOTS）"
	}
	statuses = append(statuses, capabilityStatus{
		name: "files", version: 1, available: filesAvailable,
		reasonCode: filesReason, reasonDetail: filesDetail,
		facts: map[string]any{"filesRootsCount": allowedRootCount()},
	})

	processesOK := processesAvailable()
	reason, detail := platformReason(runtime.GOOS == "linux" || runtime.GOOS == "windows", processesOK, "进程与端口采集不可用")
	statuses = append(statuses, capabilityStatus{
		name: "processes", version: 1, available: processesOK,
		reasonCode: reason, reasonDetail: detail,
	})

	systemdOK := systemdAvailable(ctx)
	reason, detail = platformReason(runtime.GOOS == "linux", systemdOK, "systemd D-Bus 不可用或权限不足")
	statuses = append(statuses, capabilityStatus{
		name: "systemd", version: 1, available: systemdOK,
		reasonCode: reason, reasonDetail: detail,
	})

	cronOK := cronAvailable()
	reason, detail = platformReason(runtime.GOOS == "linux", cronOK, "/etc/cron.d 不存在或不可写")
	statuses = append(statuses, capabilityStatus{
		name: "cron", version: 1, available: cronOK,
		reasonCode: reason, reasonDetail: detail,
	})

	logFollowOK := logFollowAvailable()
	reason, detail = platformReason(runtime.GOOS == "linux", logFollowOK, "未找到 journalctl/tail")
	statuses = append(statuses, capabilityStatus{
		name: "log-follow", version: 1, available: logFollowOK,
		reasonCode: reason, reasonDetail: detail,
	})

	containerReason, containerDetail := platformReason(runtime.GOOS == "linux", dockerAvailable, "Docker Engine API 不可达")
	containerFacts := map[string]any{
		"dockerAvailable": dockerAvailable,
		"runtime":         runtime.GOOS,
	}
	statuses = append(statuses,
		capabilityStatus{
			name: "container-ops", version: 1, available: dockerAvailable,
			reasonCode: containerReason, reasonDetail: containerDetail, facts: containerFacts,
		},
		capabilityStatus{
			name: "app-deploy", version: 1, available: dockerAvailable,
			reasonCode: containerReason, reasonDetail: containerDetail, facts: containerFacts,
		},
	)

	processDeployOK := processDeployAvailable()
	processDeploySupported := runtime.GOOS == "linux" || runtime.GOOS == "windows"
	processDeployReason, processDeployDetail := "", ""
	if !processDeployOK {
		if processDeploySupported {
			processDeployReason = "permission_denied"
			processDeployDetail = "需要 root/systemd 可写目录或管理员权限"
		} else {
			processDeployReason = "unsupported"
			processDeployDetail = "当前平台不支持进程部署"
		}
	}
	statuses = append(statuses, capabilityStatus{
		name: "process-deploy", version: 1, available: processDeployOK,
		reasonCode: processDeployReason, reasonDetail: processDeployDetail,
	})

	statuses = append(statuses, capabilityStatus{
		name:      "network-interfaces",
		version:   1,
		available: true,
		facts:     collectNetworkFacts(),
	})

	return statuses
}

func buildCapabilityReport(statuses []capabilityStatus, revision uint64, observedAt time.Time) *agentv1.CapabilityReport {
	entries := make([]*agentv1.CapabilityEntry, 0, len(statuses))
	for _, status := range statuses {
		facts := ""
		if len(status.facts) > 0 {
			if raw, err := json.Marshal(status.facts); err == nil {
				facts = string(raw)
			}
		}
		entries = append(entries, &agentv1.CapabilityEntry{
			Name:         status.name,
			Version:      status.version,
			Available:    status.available,
			ReasonCode:   status.reasonCode,
			ReasonDetail: status.reasonDetail,
			FactsJson:    facts,
		})
	}
	return &agentv1.CapabilityReport{
		SchemaVersion:    capabilitySchemaVersion,
		Revision:         revision,
		ObservedAtUnixMs: observedAt.UnixMilli(),
		Capabilities:     entries,
	}
}

func availableCapabilities(statuses []capabilityStatus) []string {
	caps := make([]string, 0, len(statuses))
	seen := make(map[string]bool, len(statuses))
	for _, status := range statuses {
		if status.available && !seen[status.name] {
			seen[status.name] = true
			caps = append(caps, status.name)
		}
	}
	return caps
}

// probeCapabilities 只广告实际可用的能力；不可用项由控制面据此禁用入口并展示原因。
func probeCapabilities(ctx context.Context, dockerAvailable bool) []string {
	return availableCapabilities(collectCapabilityStatuses(ctx, dockerAvailable))
}

func capabilityReportFingerprint(report *agentv1.CapabilityReport) (string, error) {
	if report == nil {
		return "", nil
	}
	copyReport := &agentv1.CapabilityReport{
		SchemaVersion: report.SchemaVersion,
		Capabilities:  report.Capabilities,
	}
	raw, err := json.Marshal(copyReport)
	if err != nil {
		return "", err
	}
	return string(raw), nil
}
