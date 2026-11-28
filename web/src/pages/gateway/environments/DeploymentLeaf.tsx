import type { DeploymentProbe, DeploymentSummary } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { DeploymentTools } from "./DeploymentTools";

export function DeploymentLeaf({
  deployment,
  probe,
  canWrite,
  canOffline,
  onEdit,
  onRotate,
  onProbe,
  onClone,
  onOffline,
  onSecurity,
  probing,
}: {
  deployment: DeploymentSummary;
  probe?: DeploymentProbe;
  canWrite: boolean;
  canOffline: boolean;
  probing: boolean;
  onEdit: () => void;
  onRotate: () => void;
  onProbe: () => void;
  onClone: () => void;
  onOffline: () => void;
  onSecurity: () => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const health = labels.health(deployment.lastHealthStatus);
  const release = labels.release(deployment.appliedReleaseId ? "converged" : null);

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.environments.leafRecord")} · ${deployment.id.slice(0, 8)}`}
      title={deployment.name}
      subtitle={`${deployment.environmentName} · ${deployment.adminUrl}`}
      status={{ status: health.status, label: health.label }}
      footerLeft="control.gateway_deployments"
      footerRight={formatDateTime(deployment.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.environments.version")}</dt>
          <dd className="tnum">{deployment.apisixVersion ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.dataPlaneUrl")}</dt>
          <dd>{deployment.dataPlaneUrl ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.catalogHash")}</dt>
          <dd className="tnum">{deployment.pluginCatalogHash?.slice(0, 16) ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.catalogUpdated")}</dt>
          <dd className="tnum">{formatDateTime(deployment.pluginCatalogUpdatedAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.streamSupport")}</dt>
          <dd>{labels.streamSupport(deployment.streamSupported)}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.streamProbedAt")}</dt>
          <dd className="tnum">{formatDateTime(deployment.streamProbedAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("gateway.security.identityMode")}</dt>
          <dd>
            {t(`gateway.security.mode.${deployment.identityMode}`)}
            {deployment.unsafePluginsEnabled ? (
              <span className="tag" style={{ marginLeft: 7 }}>
                {t("gateway.security.unsafeEnabledTag")}
              </span>
            ) : null}
            {deployment.nativeResourcesEnabled ? (
              <span className="tag" style={{ marginLeft: 7 }}>
                {t("gateway.environments.nativeTag")}
              </span>
            ) : null}
          </dd>
        </div>
        <div>
          <dt>{t("gateway.environments.latency")}</dt>
          <dd className="tnum">
            {deployment.lastHealthLatencyMs === null ? "—" : `${deployment.lastHealthLatencyMs} ms`}
          </dd>
        </div>
        <div>
          <dt>{t("gateway.environments.targetRelease")}</dt>
          <dd className="tnum">{deployment.targetReleaseId?.slice(0, 8) ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.appliedRelease")}</dt>
          <dd className="tnum">{deployment.appliedReleaseId?.slice(0, 8) ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.adminFingerprint")}</dt>
          <dd className="tnum">{deployment.credential?.adminKeyFingerprint ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.viewerFingerprint")}</dt>
          <dd className="tnum">{deployment.credential?.viewerKeyFingerprint ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.lastChecked")}</dt>
          <dd className="tnum">{formatDateTime(deployment.lastHealthAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("gateway.applications.table.routes")}</dt>
          <dd className="tnum">{deployment.routeCount}</dd>
        </div>
      </dl>

      {deployment.lastHealthError ? (
        <div className="notice notice--error" role="status">
          {deployment.lastHealthError}
        </div>
      ) : null}

      {deployment.streamProbeError ? (
        <div className="notice" role="status">
          {deployment.streamProbeError}
        </div>
      ) : null}

      {probe ? (
        <div className="notice" role="status">
          <StatusMark
            status={labels.health(probe.healthStatus).status}
            label={labels.health(probe.healthStatus).label}
          />
          <span className="tnum">
            {probe.latencyMs} ms · {probe.pluginCount} http · {probe.streamPluginCount} stream ·
            Admin {probe.adminKeyValid ? "✓" : "✕"} · Viewer {probe.viewerKeyValid ? "✓" : "✕"}
          </span>
          <ul>
            <li>
              {t("gateway.environments.catalogHash")}: {probe.pluginCatalogHash?.slice(0, 16) ?? "—"}
            </li>
            <li>
              {t("gateway.environments.streamSupport")}: {labels.streamSupport(probe.streamSupported)}
            </li>
            {probe.streamError || probe.error || probe.catalogWarning ? (
              <li>{probe.streamError ?? probe.error ?? probe.catalogWarning}</li>
            ) : null}
          </ul>
        </div>
      ) : null}

      <DeploymentTools deploymentId={deployment.id} canWrite={canWrite} />

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small" onClick={onProbe} disabled={probing}>
            {probing ? t("gateway.environments.probing") : t("gateway.environments.probe")}
          </button>
          <button type="button" className="btn btn-small" onClick={onRotate}>
            {t("gateway.environments.rotateKeys")}
          </button>
          <button type="button" className="btn btn-small" onClick={onClone}>
            {t("gateway.environments.clone")}
          </button>
          <button type="button" className="btn btn-small" onClick={onSecurity}>
            {t("gateway.security.title")}
          </button>
        </div>
      ) : null}

      {canOffline ? (
        <div className="danger-zone">
          <h3>{t("gateway.environments.dangerZone")}</h3>
          <p className="hint">{t("gateway.environments.offlineHint")}</p>
          <button type="button" className="btn btn-small btn-quiet" onClick={onOffline}>
            {t("gateway.environments.offline")}
          </button>
        </div>
      ) : null}

      <h3>{t("gateway.releases.title")}</h3>
      <ul className="leaf-refs">
        <li className="ref ref--strong">
          <i aria-hidden="true" />
          <span>{t("gateway.environments.appliedRelease")}</span>
          <b>{release.label}</b>
        </li>
        <li className="ref ref--medium">
          <i aria-hidden="true" />
          <span>{t("gateway.applications.title")}</span>
          <b>{deployment.applicationCount}</b>
        </li>
        <li className="ref ref--medium">
          <i aria-hidden="true" />
          <span>{t("gateway.upstreams.title")}</span>
          <b>{deployment.clusterCount}</b>
        </li>
        <li className="ref ref--dim">
          <i aria-hidden="true" />
          <span>{t("gateway.environments.plugins")}</span>
          <b>{deployment.pluginInventoryHash ? deployment.pluginInventoryHash.slice(0, 8) : "—"}</b>
        </li>
      </ul>
    </DetailLeaf>
  );
}
