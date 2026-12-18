import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import type { AppDeploymentDetail } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useAppLabels } from "./appsFormat";

export function DeploymentOverview({ detail, canExpose, onExpose }: {
  detail: AppDeploymentDetail;
  canExpose: boolean;
  onExpose: () => void;
}) {
  const { t, lang } = useI18n();
  const labels = useAppLabels();
  const { summary, config, secretKeys, lastCheck } = detail;

  return (
    <div className="f-stack">
      <dl className="apps-meta">
        <div><dt>{t("apps.deployments.detail.package")}</dt><dd>{summary.packageName} <span className="mono">{summary.packageVersion}</span></dd></div>
        <div><dt>{t("apps.deployments.detail.node")}</dt><dd>{summary.nodeName}</dd></div>
        <div><dt>{t("apps.deployments.detail.target")}</dt><dd className="mono">{summary.targetRevisionNumber ?? "—"}</dd></div>
        <div><dt>{t("apps.deployments.detail.applied")}</dt><dd className="mono">{summary.appliedRevisionNumber ?? "—"}</dd></div>
        <div><dt>{t("apps.deployments.table.status")}</dt><dd><StatusBadge tone={labels.statusTone(summary.status)}>{labels.status(summary.status)}</StatusBadge></dd></div>
        <div><dt>{t("apps.deployments.table.health")}</dt><dd><StatusBadge tone={labels.healthTone(summary.health)}>{labels.health(summary.health)}</StatusBadge></dd></div>
      </dl>

      <section className="apps-section" aria-labelledby="deployment-ports">
        <h2 id="deployment-ports">{t("apps.deployments.detail.ports")}</h2>
        <p className="mono">
          {summary.ports.length === 0
            ? "—"
            : summary.ports.map((port) => {
              const bind = port.hostIp ? `${port.hostIp}:${port.hostPort}` : `${port.hostPort}`;
              return `${port.containerName}/${port.portName} ${bind}→${port.containerPort}/${port.protocol}`;
            }).join(" · ")}
        </p>
        {canExpose && summary.ports.length > 0 ? (
          <div className="apps-section-foot">
            <Button size="small" variant="secondary" onClick={onExpose}>
              {t("apps.expose.action")}
            </Button>
            <span className="f-field__hint">{t("apps.expose.portsHint")}</span>
          </div>
        ) : null}
      </section>

      <section className="apps-section" aria-labelledby="deployment-config">
        <h2 id="deployment-config">{t("apps.wizard.reviewConfig")}</h2>
        {Object.keys(config).length === 0 ? <p className="f-field__hint">—</p> : (
          <dl className="apps-meta">
            {Object.entries(config).map(([key, value]) => (
              <div key={key}><dt>{key}</dt><dd className="mono">{value || "—"}</dd></div>
            ))}
          </dl>
        )}
        <p className="f-field__hint">
          {t("apps.deployments.detail.secrets")}: {secretKeys.length > 0 ? secretKeys.join(", ") : t("apps.deployments.detail.noSecrets")}
        </p>
      </section>

      <section className="apps-section" aria-labelledby="deployment-check">
        <h2 id="deployment-check">{t("apps.deployments.detail.lastCheck")}</h2>
        {lastCheck ? (
          <div className="f-stack">
            <p>
              <span className="mono">{formatDateTime(lastCheck.checkedAt, lang)}</span>
              {" · "}
              {lastCheck.ok ? t("apps.deployments.detail.checkOk") : lastCheck.summary}
            </p>
            {lastCheck.diffs.length > 0 && (
              <ul className="apps-diffs">{lastCheck.diffs.map((diff) => <li key={diff}>{diff}</li>)}</ul>
            )}
          </div>
        ) : <p className="f-field__hint">{t("apps.deployments.detail.noCheck")}</p>}
      </section>
    </div>
  );
}
