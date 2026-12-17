import { useQuery } from "@tanstack/react-query";
import { instancesApi } from "@/panel/api";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { formatDateTime } from "@/shared/lib/format";
import { actionReasonText, reasonLabel, remediationLabel } from "../shared/capabilityReason";

/** 实例详情内的能力矩阵：运行时、路径可写性、端口段、插件、证书与指标。 */
export function InstanceCapabilityMatrix({ instanceId }: { instanceId: string }) {
  const { t, lang } = useI18n();
  const query = useQuery({
    queryKey: ["gateway-instance-capabilities", instanceId],
    queryFn: () => instancesApi.capabilities(instanceId),
    staleTime: 10_000,
  });

  if (query.isLoading) {
    return <p className="f-field__hint">{t("common.loading")}</p>;
  }

  if (query.isError || !query.data) {
    return <p className="f-notice f-notice--danger" role="alert">{t("gateway.instances.capabilities.title")}</p>;
  }

  const data = query.data;
  const external = data.deploymentKind === "external";
  const runtime = data.runtimes.find((item) => item.available) ?? data.runtimes[0];

  return (
    <div className="instance-capabilities">
      {data.stale ? (
        <p className="f-notice" role="status">
          {t("servers.telemetry.stale")}
          {data.observedAt ? ` · ${formatDateTime(data.observedAt, lang)}` : ""}
          {data.manifestError ? ` · ${data.manifestError}` : ""}
        </p>
      ) : null}
      {!external ? (
        <div className="instance-capability-block">
          <h4>{t("gateway.instances.capabilities.agent")}</h4>
          <p className="f-field__hint">
            {data.agentEnrolled
              ? `${data.agentName ?? data.agentId ?? "—"} · ${data.agentOnline
                ? t("gateway.instances.capabilities.online")
                : t("gateway.instances.capabilities.offline")}${data.agentStatus ? ` · ${data.agentStatus}` : ""}`
              : t("gateway.instances.agentNotEnrolled")}
            {data.observedAt ? ` · ${formatDateTime(data.observedAt, lang)}` : ""}
          </p>
        </div>
      ) : null}

      <div className="instance-capability-block">
        <h4>{t("gateway.instances.capabilities.runtime")}</h4>
        {runtime ? (
          <dl className="instance-capability-grid">
            <div><dt>{runtime.kind}</dt><dd>{runtime.available && runtime.running
              ? t("gateway.instances.capabilities.enabled")
              : t("gateway.instances.capabilities.disabled")}</dd></div>
            <div>
              <dt>{t("gateway.instances.capabilities.plugins")}</dt>
              <dd>{runtime.pluginsWritable
                ? t("gateway.instances.capabilities.writable")
                : t("gateway.instances.capabilities.readOnly")}</dd>
            </div>
            <div><dt>config</dt><dd>{runtime.configWritable
              ? t("gateway.instances.capabilities.writable")
              : t("gateway.instances.capabilities.readOnly")}</dd></div>
            {runtime.reasonCode ? (
              <div><dt>reason</dt><dd><code>{runtime.reasonCode}</code></dd></div>
            ) : null}
          </dl>
        ) : (
          <p className="f-field__hint">{t("gateway.instances.capabilities.noRuntime")}</p>
        )}
      </div>

      <div className="instance-capability-block">
        <h4>{t("gateway.instances.capabilities.plugins")}</h4>
        <p className="f-field__hint">
          {t("gateway.instances.capabilities.plugins")} · {data.plugins.installationEnabled
            ? data.plugins.supported && data.plugins.writable
              ? t("gateway.instances.capabilities.enabled")
              : t("gateway.instances.capabilities.disabled")
            : t("gateway.capability.reason.plugin_installations_disabled")}
          {data.plugins.path ? ` (${data.plugins.path})` : ""}
        </p>
        {data.deploymentKind === "managed" && data.plugins.installationEnabled
          && !data.plugins.writable ? (
          <p className="f-notice" role="note">{t("gateway.instances.capabilities.demoNotice")}</p>
        ) : null}
      </div>

      <div className="instance-capability-block">
        <h4>{t("gateway.instances.capabilities.portRange")}</h4>
        <p className="f-field__hint">
          {data.portRange.start !== null && data.portRange.end !== null
            ? `${data.portRange.start}-${data.portRange.end}${data.portRange.source ? ` · ${data.portRange.source}` : ""}`
            : t("gateway.capability.reason.port_range_missing")}
          {data.portRange.validationError ? ` · ${data.portRange.validationError}` : ""}
        </p>
        {data.portRange.observedMappings.length > 0 ? (
          <p className="f-field__hint mono">
            {data.portRange.observedMappings
              .map((item) => `${item.hostIp || "0.0.0.0"}:${item.hostPort}→${item.containerPort}/${item.protocol}`)
              .join(" · ")}
          </p>
        ) : null}
      </div>

      <div className="instance-capability-block">
        <h4>{t("gateway.instances.capabilities.metrics")}</h4>
        <p className="f-field__hint">
          {data.metrics.configured
            ? <span className="mono">{data.metrics.endpoint}</span>
            : t("gateway.capability.reason.metrics_not_configured")}
        </p>
      </div>

      <div className="instance-capability-block">
        <h4>{t("gateway.instances.capabilities.certificate")}</h4>
        <p className="f-field__hint">
          {data.certificate.agentStatus ?? "—"}
          {data.certificate.expiresAt
            ? ` · ${t("gateway.instances.capabilities.expires")} ${formatDateTime(data.certificate.expiresAt, lang)}`
            : ""}
          {data.certificate.reenrollRequired ? ` · ${t("gateway.instances.capabilities.reenroll")}` : ""}
        </p>
      </div>

      <div className="instance-capability-block">
        <h4>{t("gateway.instances.capabilities.actions")}</h4>
        <ul className="instance-capability-actions">
          {data.actions.map((action) => {
            const reason = actionReasonText(t, action);
            const operationKey = `gateway.instances.action.${action.operation}` as MessageKey;
            return (
              <li key={action.operation} title={reason ?? undefined}>
                <span>{t(operationKey)}</span>
                <span className={action.enabled ? "is-ok" : "is-blocked"}>
                  {action.enabled
                    ? t("gateway.instances.capabilities.enabled")
                    : reasonLabel(t, action.reasonCode, action.remediation)}
                </span>
                {!action.enabled && action.reasonCode ? (
                  <small className="f-field__hint">
                    {remediationLabel(t, action.reasonCode, action.remediation)}
                  </small>
                ) : null}
              </li>
            );
          })}
        </ul>
      </div>
    </div>
  );
}
