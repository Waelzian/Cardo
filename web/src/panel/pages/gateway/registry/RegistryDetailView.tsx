import { ArrowLeft } from "lucide-react";
import { Link } from "react-router-dom";
import type { DriftCheck, GatewayRegistryEntry } from "@/shared/api/types";
import { WorkspaceFooter, WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { shortHash, useGatewayLabels } from "../shared/gatewayFormat";
import { InstancesSection } from "./InstancesSection";
import "./RegistryPage.css";

export function RegistryDetailView({
  entry, canWrite, probing, checking, checkResult,
  onBack, onProbe, onCheckDrift, onEdit, onEditRegistration, onCredentials, onGrants, onOffline,
  canPublish, canManageGrants,
}: {
  entry: GatewayRegistryEntry;
  canWrite: boolean;
  probing: boolean;
  checking: boolean;
  checkResult: DriftCheck | null;
  onBack: () => void;
  onProbe: () => void;
  onCheckDrift: () => void;
  onEdit: () => void;
  onEditRegistration: () => void;
  onCredentials: () => void;
  onGrants: () => void;
  onOffline: () => void;
  canPublish: boolean;
  canManageGrants: boolean;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const health = labels.health(entry.healthStatus);
  const release = releaseLabel(entry, t);
  const capabilities = entry.capabilities;

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.registry.detail.back")}
      </Button>
      <WorkspaceHeading
        title={entry.name}
        description={entry.hostNodeName ? `${entry.hostNodeName} · ${entry.adminUrl}` : entry.adminUrl}
        status={<GatewayStatusBadge status={health.status}>{health.label}</GatewayStatusBadge>}
        actions={
          <>
            {canManageGrants ? (
              <Button variant="quiet" onClick={onGrants}>{t("gateway.grants.manage")}</Button>
            ) : null}
            {canWrite ? (
              <>
                <Button variant="secondary" onClick={onProbe} busy={probing}>
                  {probing ? t("gateway.environments.probing") : t("gateway.environments.probe")}
                </Button>
                <Button variant="secondary" onClick={onCheckDrift} busy={checking}>
                  {checking ? t("gateway.registry.detail.checking") : t("gateway.registry.detail.checkDrift")}
                </Button>
                <Button variant="quiet" onClick={onCredentials}>
                  {t("gateway.environments.credentialsTitle")}
                </Button>
                <Button variant="primary" onClick={onEdit}>{t("gateway.registry.detail.edit")}</Button>
                {canPublish ? (
                  <Button variant="danger" onClick={onOffline}>
                    {t(entry.kind === "external"
                      ? "gateway.environments.deregister"
                      : "gateway.environments.offline")}
                  </Button>
                ) : null}
              </>
            ) : null}
          </>
        }
      />

      {entry.kind === "external" ? (
        <p className="registry-detail-notice" role="note">{t("gateway.registry.detail.externalNotice")}</p>
      ) : null}

      {checkResult ? (
        <p className={checkResult.ok ? "f-notice" : "f-notice f-notice--danger"}
          role="status">
          {checkResult.ok
            ? checkResult.summary ?? (checkResult.hasDrift
              ? t("gateway.registry.detail.driftFound")
              : t("gateway.registry.detail.noDrift"))
            : checkResult.error ?? t("gateway.registry.detail.checkFailed")}
          <small> · {formatDateTime(checkResult.checkedAt, lang)}</small>
        </p>
      ) : null}

      <WorkspaceSection
        title={t("gateway.registry.detail.section.registration")}
        actions={canWrite ? (
          <Button size="small" variant="quiet" onClick={onEditRegistration}>
            {t("gateway.registry.form.title")}
          </Button>
        ) : null}
      >
        <dl className="f-meta">
          <div>
            <dt>{t("gateway.registry.table.kind")}</dt>
            <dd><span className="registry-kind">{t(`gateway.registry.kind.${entry.kind}`)}</span></dd>
          </div>
          <div>
            <dt>{t("gateway.environments.hostNode")}</dt>
            <dd>{entry.hostNodeName ?? t("gateway.environments.hostNodeNone")}</dd>
          </div>
          {entry.sourceAppDeploymentId ? (
            <div>
              <dt>{t("gateway.registry.detail.sourceApp")}</dt>
              <dd>
                <Link
                  className="workspace-record-link"
                  to={`/nodes/deployments/${entry.sourceAppDeploymentId}`}
                >
                  {t("gateway.registry.detail.sourceAppOpen")}
                </Link>
              </dd>
            </div>
          ) : null}
          <div><dt>{t("gateway.environments.table.adminUrl")}</dt><dd className="mono">{entry.adminUrl}</dd></div>
          <div><dt>{t("gateway.environments.dataPlaneUrl")}</dt><dd className="mono">{entry.dataPlaneUrl ?? "—"}</dd></div>
          <div><dt>{t("gateway.security.identityMode")}</dt><dd>{t(`gateway.security.mode.${entry.identityMode}`)}</dd></div>
          <div>
            <dt>{t("gateway.registry.detail.cardoAuthVersion")}</dt>
            <dd className="mono">{entry.cardoAuthVersion ?? "—"}</dd>
          </div>
          <div>
            <dt>{t("gateway.registry.detail.cardoAuthPresent")}</dt>
            <dd>{entry.cardoAuthPresent === null
              ? t("gateway.registry.cardoAuth.unknown")
              : entry.cardoAuthPresent
                ? t("gateway.registry.cardoAuth.loaded")
                : t("gateway.registry.cardoAuth.notLoaded")}</dd>
          </div>
          <div>
            <dt>{t("gateway.registry.detail.certificatePush")}</dt>
            <dd>{entry.capabilities.certificatePush
              ? t("gateway.registry.detail.on")
              : t("gateway.registry.detail.off")}</dd>
          </div>
        </dl>
      </WorkspaceSection>

      <InstancesSection deploymentId={entry.id} deploymentKind={entry.kind} canWrite={canWrite} />

      <WorkspaceSection title={t("gateway.registry.detail.section.capabilities")}>
        <dl className="f-meta">
          <Capability label={t("gateway.registry.capability.configure")} value={t("gateway.registry.capability.allowed")} />
          <Capability label={t("gateway.registry.capability.publish")} value={t("gateway.registry.capability.allowed")} />
          <Capability
            label={t("gateway.registry.capability.reconcile")}
            on={capabilities.reconcile}
            value={t(capabilities.reconcile
              ? "gateway.registry.capability.allowed"
              : "gateway.registry.capability.reportOnly")}
          />
          <Capability
            label={t("gateway.registry.capability.pluginInstall")}
            on={capabilities.pluginInstall}
            value={t(capabilities.pluginInstall
              ? "gateway.registry.capability.allowed"
              : entry.kind === "external"
                ? "gateway.registry.capability.operatorManaged"
                : "gateway.registry.capability.blocked")}
          />
          <Capability
            label={t("gateway.registry.capability.certificatePush")}
            on={capabilities.certificatePush}
            value={t(capabilities.certificatePush
              ? "gateway.registry.capability.allowed"
              : "gateway.registry.capability.blocked")}
          />
          <Capability
            label={t("gateway.registry.capability.agentEnroll")}
            on={capabilities.agentEnroll}
            value={t(capabilities.agentEnroll
              ? "gateway.registry.capability.allowed"
              : "gateway.registry.capability.operatorManaged")}
          />
          <Capability
            label={t("gateway.registry.capability.deregister")}
            value={t(capabilities.deregisterMode === "purge"
              ? "gateway.registry.capability.purge"
              : "gateway.registry.capability.registryOnly")}
          />
        </dl>
      </WorkspaceSection>

      <WorkspaceSection title={t("gateway.registry.detail.section.runtime")}>
        <dl className="f-meta">
          <div><dt>{t("gateway.environments.health")}</dt><dd>{health.label}</dd></div>
          <div><dt>{t("gateway.environments.latency")}</dt><dd>{entry.healthLatencyMs === null ? "—" : `${entry.healthLatencyMs} ms`}</dd></div>
          <div><dt>{t("gateway.environments.lastChecked")}</dt><dd>{formatDateTime(entry.healthCheckedAt, lang)}</dd></div>
          <div><dt>{t("gateway.environments.version")}</dt><dd className="mono">{entry.apisixVersion ?? "—"}</dd></div>
          <div><dt>{t("gateway.registry.detail.agents")}</dt><dd className="mono">{entry.onlineAgentCount}/{entry.agentCount}</dd></div>
          <div><dt>{t("gateway.registry.table.drift")}</dt><dd>{t(entry.hasOpenDrift ? "gateway.registry.drift.open" : "gateway.registry.drift.none")}</dd></div>
        </dl>
      </WorkspaceSection>

      <WorkspaceSection title={t("gateway.registry.detail.section.release")}>
        <dl className="f-meta">
          <div><dt>{t("gateway.registry.detail.targetRelease")}</dt><dd className="mono">{shortHash(entry.targetReleaseId)}</dd></div>
          <div><dt>{t("gateway.registry.detail.appliedRelease")}</dt><dd className="mono">{shortHash(entry.appliedReleaseId)}</dd></div>
          <div><dt>{t("gateway.registry.table.release")}</dt><dd>{release}</dd></div>
        </dl>
      </WorkspaceSection>

      <WorkspaceFooter actions={null}>{formatDateTime(entry.updatedAt, lang)}</WorkspaceFooter>
    </article>
  );
}

function Capability({ label, value, on }: { label: string; value: string; on?: boolean }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd className={on === false ? "registry-capability-state" : "registry-capability-state--on"}>{value}</dd>
    </div>
  );
}

function releaseLabel(
  entry: GatewayRegistryEntry,
  t: (key: MessageKey) => string,
) {
  if (!entry.targetReleaseId) {
    return t("gateway.registry.release.none");
  }

  return t(entry.targetReleaseId === entry.appliedReleaseId
    ? "gateway.registry.release.converged"
    : "gateway.registry.release.pending");
}
