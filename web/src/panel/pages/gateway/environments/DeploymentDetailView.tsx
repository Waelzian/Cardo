import { ArrowLeft } from "lucide-react";
import type { DeploymentProbe, DeploymentSummary } from "@/shared/api/types";
import { WorkspaceFooter, WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { DeploymentTools } from "./DeploymentTools";
import "../registry/RegistryPage.css";

export function DeploymentDetailView({
  deployment,
  probe,
  canWrite,
  canOffline,
  probing,
  onBack,
  onEdit,
  onRotate,
  onProbe,
  onClone,
  onOffline,
  onSecurity,
  onRegistry,
}: {
  deployment: DeploymentSummary;
  probe?: DeploymentProbe;
  canWrite: boolean;
  canOffline: boolean;
  probing: boolean;
  onBack: () => void;
  onEdit: () => void;
  onRotate: () => void;
  onProbe: () => void;
  onClone: () => void;
  onOffline: () => void;
  onSecurity: () => void;
  onRegistry: () => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const health = labels.health(deployment.lastHealthStatus);
  const release = labels.release(deployment.appliedReleaseId ? "converged" : null);
  const external = deployment.kind === "external";

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.environments.backToList")}
      </Button>
      <WorkspaceHeading
        title={deployment.name}
        description={`${deployment.environmentName} · ${deployment.adminUrl}`}
        status={<GatewayStatusBadge status={health.status}>{health.label}</GatewayStatusBadge>}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="secondary" onClick={onProbe} busy={probing}>
              {probing ? t("gateway.environments.probing") : t("gateway.environments.probe")}
            </Button>
            <Button variant="secondary" onClick={onRotate}>{t("gateway.environments.rotateKeys")}</Button>
            <Button variant="secondary" onClick={onClone}>{t("gateway.environments.clone")}</Button>
            <Button variant="secondary" onClick={onRegistry}>{t("gateway.registry.detail.edit")}</Button>
            <Button variant="secondary" onClick={onSecurity}>{t("gateway.security.title")}</Button>
          </>
        )}
      />

      {deployment.lastHealthError ? <p className="f-notice f-notice--danger" role="status">{deployment.lastHealthError}</p> : null}
      {deployment.streamProbeError ? <p className="f-notice" role="status">{deployment.streamProbeError}</p> : null}

      <WorkspaceSection title={`${t("gateway.environments.leafRecord")} · ${deployment.id.slice(0, 8)}`}>
        <dl className="f-meta">
          <div><dt>{t("gateway.environments.version")}</dt><dd>{deployment.apisixVersion ?? "—"}</dd></div>
          <div><dt>{t("gateway.environments.dataPlaneUrl")}</dt><dd>{deployment.dataPlaneUrl ?? "—"}</dd></div>
          <div><dt>{t("gateway.environments.catalogHash")}</dt><dd className="mono">{deployment.pluginCatalogHash?.slice(0, 16) ?? "—"}</dd></div>
          <div><dt>{t("gateway.environments.catalogUpdated")}</dt><dd>{formatDateTime(deployment.pluginCatalogUpdatedAt, lang)}</dd></div>
          <div><dt>{t("gateway.environments.streamSupport")}</dt><dd>{labels.streamSupport(deployment.streamSupported)}</dd></div>
          <div><dt>{t("gateway.environments.streamProbedAt")}</dt><dd>{formatDateTime(deployment.streamProbedAt, lang)}</dd></div>
          <div>
            <dt>{t("gateway.security.identityMode")}</dt>
            <dd>
              {t(`gateway.security.mode.${deployment.identityMode}`)}
              {deployment.unsafePluginsEnabled ? <StatusBadge tone="warning">{t("gateway.security.unsafeEnabledTag")}</StatusBadge> : null}
              {deployment.nativeResourcesEnabled ? <StatusBadge>{t("gateway.environments.nativeTag")}</StatusBadge> : null}
            </dd>
          </div>
          <div><dt>{t("gateway.environments.latency")}</dt><dd>{deployment.lastHealthLatencyMs === null ? "—" : `${deployment.lastHealthLatencyMs} ms`}</dd></div>
          <div><dt>{t("gateway.environments.targetRelease")}</dt><dd className="mono">{deployment.targetReleaseId?.slice(0, 8) ?? "—"}</dd></div>
          <div><dt>{t("gateway.environments.appliedRelease")}</dt><dd className="mono">{deployment.appliedReleaseId?.slice(0, 8) ?? "—"}</dd></div>
          <div><dt>{t("gateway.environments.adminFingerprint")}</dt><dd className="mono">{deployment.credential?.adminKeyFingerprint ?? "—"}</dd></div>
          <div><dt>{t("gateway.environments.viewerFingerprint")}</dt><dd className="mono">{deployment.credential?.viewerKeyFingerprint ?? "—"}</dd></div>
          <div><dt>{t("gateway.environments.lastChecked")}</dt><dd>{formatDateTime(deployment.lastHealthAt, lang)}</dd></div>
          <div><dt>{t("gateway.applications.table.routes")}</dt><dd>{deployment.routeCount}</dd></div>
        </dl>
      </WorkspaceSection>

      <WorkspaceSection title={t("gateway.registry.detail.section.registration")}>
        <dl className="f-meta">
          <div>
            <dt>{t("gateway.registry.table.kind")}</dt>
            <dd><span className="registry-kind">{t(`gateway.registry.kind.${deployment.kind}`)}</span></dd>
          </div>
          <div>
            <dt>{t("gateway.registry.detail.cardoAuthVersion")}</dt>
            <dd className="mono">{deployment.cardoAuthVersion ?? "—"}</dd>
          </div>
          <div>
            <dt>{t("gateway.registry.detail.cardoAuthPresent")}</dt>
            <dd>{deployment.cardoAuthPresent === null
              ? t("gateway.registry.cardoAuth.unknown")
              : deployment.cardoAuthPresent
                ? t("gateway.registry.cardoAuth.loaded")
                : t("gateway.registry.cardoAuth.notLoaded")}</dd>
          </div>
          <div>
            <dt>{t("gateway.registry.detail.certificatePush")}</dt>
            <dd>{deployment.certificatePushEnabled
              ? t("gateway.registry.detail.on")
              : t("gateway.registry.detail.off")}</dd>
          </div>
          <div>
            <dt>{t("gateway.registry.capability.reconcile")}</dt>
            <dd>{deployment.capabilities.reconcile
              ? t("gateway.registry.capability.allowed")
              : t("gateway.registry.capability.reportOnly")}</dd>
          </div>
          <div>
            <dt>{t("gateway.registry.capability.pluginInstall")}</dt>
            <dd>{deployment.capabilities.pluginInstall
              ? t("gateway.registry.capability.allowed")
              : deployment.kind === "external"
                ? t("gateway.registry.capability.operatorManaged")
                : t("gateway.registry.capability.blocked")}</dd>
          </div>
        </dl>
      </WorkspaceSection>

      {probe ? (
        <div className="f-notice" role="status">
          <GatewayStatusBadge status={labels.health(probe.healthStatus).status}>
            {labels.health(probe.healthStatus).label}
          </GatewayStatusBadge>
          <span> {probe.latencyMs} ms · {probe.pluginCount} http · {probe.streamPluginCount} stream ·
            Admin {probe.adminKeyValid ? "✓" : "✕"} · Viewer {probe.viewerKeyValid ? "✓" : "✕"}</span>
          <ul>
            <li>{t("gateway.environments.catalogHash")}: {probe.pluginCatalogHash?.slice(0, 16) ?? "—"}</li>
            <li>{t("gateway.environments.streamSupport")}: {labels.streamSupport(probe.streamSupported)}</li>
            {probe.streamError || probe.error || probe.catalogWarning ? (
              <li>{probe.streamError ?? probe.error ?? probe.catalogWarning}</li>
            ) : null}
          </ul>
        </div>
      ) : null}

      <WorkspaceSection title={t("gateway.environments.tools")}>
        <DeploymentTools deploymentId={deployment.id} canWrite={canWrite} />
      </WorkspaceSection>

      {canOffline ? (
        <WorkspaceSection
          title={t("gateway.environments.dangerZone")}
          description={t(external
            ? "gateway.environments.deregisterHint"
            : "gateway.environments.offlineHint")}
        >
          <Button size="small" variant="danger" onClick={onOffline}>
            {t(external ? "gateway.environments.deregister" : "gateway.environments.offline")}
          </Button>
        </WorkspaceSection>
      ) : null}

      <WorkspaceSection title={t("gateway.releases.title")}>
        <ul className="workspace-list">
          <li><span>{t("gateway.environments.appliedRelease")}</span><b>{release.label}</b></li>
          <li><span>{t("gateway.applications.title")}</span><b>{deployment.applicationCount}</b></li>
          <li><span>{t("gateway.upstreams.title")}</span><b>{deployment.clusterCount}</b></li>
          <li>
            <span>{t("gateway.environments.plugins")}</span>
            <b className="mono">{deployment.pluginInventoryHash ? deployment.pluginInventoryHash.slice(0, 8) : "—"}</b>
          </li>
        </ul>
      </WorkspaceSection>

      <WorkspaceFooter actions={null}>
        {formatDateTime(deployment.updatedAt, lang)}
      </WorkspaceFooter>
    </article>
  );
}
