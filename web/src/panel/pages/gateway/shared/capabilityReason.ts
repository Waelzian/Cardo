import type { MessageKey } from "@/shared/i18n/messages";

type Translate = (key: MessageKey, params?: Record<string, string | number>) => string;

const reasonKeys: Record<string, MessageKey> = {
  external_deployment: "gateway.capability.reason.external_deployment",
  plugin_installations_disabled: "gateway.capability.reason.plugin_installations_disabled",
  agent_not_enrolled: "gateway.capability.reason.agent_not_enrolled",
  agent_offline: "gateway.capability.reason.agent_offline",
  agent_draining: "gateway.capability.reason.agent_draining",
  runtime_unavailable: "gateway.capability.reason.runtime_unavailable",
  runtime_missing: "gateway.capability.reason.runtime_missing",
  container_missing: "gateway.capability.reason.container_missing",
  container_not_running: "gateway.capability.reason.container_not_running",
  permission_denied: "gateway.capability.reason.permission_denied",
  plugins_read_only: "gateway.capability.reason.plugins_read_only",
  config_read_only: "gateway.capability.reason.config_read_only",
  port_not_published: "gateway.capability.reason.port_not_published",
  port_out_of_range: "gateway.capability.reason.port_out_of_range",
  port_range_missing: "gateway.capability.reason.port_range_missing",
  operation_unsupported: "gateway.capability.reason.operation_unsupported",
  certificate_push_disabled: "gateway.capability.reason.certificate_push_disabled",
  metrics_not_configured: "gateway.capability.reason.metrics_not_configured",
  instance_disabled: "gateway.capability.reason.instance_disabled",
  capability_unavailable: "gateway.capability.reason.capability_unavailable",
  docker_unavailable: "gateway.capability.reason.docker_unavailable",
  files_disabled: "gateway.capability.reason.files_disabled",
  terminal_disabled: "gateway.capability.reason.terminal_disabled",
  read_only: "gateway.capability.reason.read_only",
};

const remediationKeys: Record<string, MessageKey> = {
  external_deployment: "gateway.capability.remediation.external_deployment",
  plugin_installations_disabled: "gateway.capability.remediation.plugin_installations_disabled",
  agent_not_enrolled: "gateway.capability.remediation.agent_not_enrolled",
  agent_offline: "gateway.capability.remediation.agent_offline",
  agent_draining: "gateway.capability.remediation.agent_draining",
  runtime_unavailable: "gateway.capability.remediation.runtime_unavailable",
  runtime_missing: "gateway.capability.remediation.runtime_missing",
  container_not_running: "gateway.capability.remediation.container_not_running",
  plugins_read_only: "gateway.capability.remediation.plugins_read_only",
  config_read_only: "gateway.capability.remediation.config_read_only",
  port_not_published: "gateway.capability.remediation.port_not_published",
  port_out_of_range: "gateway.capability.remediation.port_out_of_range",
  port_range_missing: "gateway.capability.remediation.port_range_missing",
  operation_unsupported: "gateway.capability.remediation.operation_unsupported",
  certificate_push_disabled: "gateway.capability.remediation.certificate_push_disabled",
  metrics_not_configured: "gateway.capability.remediation.metrics_not_configured",
  instance_disabled: "gateway.capability.remediation.instance_disabled",
  capability_unavailable: "gateway.capability.remediation.capability_unavailable",
  docker_unavailable: "gateway.capability.remediation.docker_unavailable",
  files_disabled: "gateway.capability.remediation.files_disabled",
  terminal_disabled: "gateway.capability.remediation.terminal_disabled",
  read_only: "gateway.capability.remediation.read_only",
};

export function reasonLabel(t: Translate, code: string | null | undefined, fallback?: string | null): string {
  if (!code) {
    return fallback ?? "";
  }

  const key = reasonKeys[code];
  return key ? t(key) : (fallback ?? code);
}

export function remediationLabel(
  t: Translate,
  code: string | null | undefined,
  fallback?: string | null,
): string {
  const key = code ? remediationKeys[code] : undefined;
  return key ? t(key) : (fallback ?? "");
}

export function actionReasonText(
  t: Translate,
  action: { enabled: boolean; reasonCode: string | null; remediation: string | null } | undefined,
): string | null {
  if (!action || action.enabled || !action.reasonCode) {
    return null;
  }

  const reason = reasonLabel(t, action.reasonCode, action.remediation);
  const remediation = remediationLabel(t, action.reasonCode, action.remediation);
  return remediation && remediation !== reason
    ? `${action.reasonCode} · ${reason} · ${remediation}`
    : `${action.reasonCode} · ${reason}`;
}
