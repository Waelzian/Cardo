import { ArrowLeft } from "lucide-react";
import type { Destination, UpstreamCluster } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function UpstreamDetailView({
  cluster,
  canWrite,
  onBack,
  onEdit,
  onDelete,
  onAddDestination,
  onEditDestination,
  onDeleteDestination,
}: {
  cluster: UpstreamCluster;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onDelete: () => void;
  onAddDestination: () => void;
  onEditDestination: (destination: Destination) => void;
  onDeleteDestination: (destination: Destination) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.upstreams.backToList")}
      </Button>
      <WorkspaceHeading
        title={cluster.name}
        description={`${cluster.scheme} · ${labels.lbType(cluster.lbType)} · ${labels.passHost(cluster.passHost)}`}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <AdvancedPatchButton deploymentId={cluster.deploymentId} kind="upstream" resourceId={cluster.id} />
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      <dl className="f-meta">
        <div>
          <dt>{t("gateway.upstreams.form.timeouts")}</dt>
          <dd>{cluster.connectTimeout} / {cluster.sendTimeout} / {cluster.readTimeout}</dd>
        </div>
        <div><dt>{t("gateway.upstreams.form.retries")}</dt><dd>{cluster.retries}</dd></div>
        <div><dt>{t("gateway.upstreams.form.upstreamHost")}</dt><dd>{cluster.upstreamHost ?? "—"}</dd></div>
        <div><dt>{t("gateway.upstreams.table.routes")}</dt><dd>{cluster.routeCount}</dd></div>
        <div>
          <dt>{t("gateway.upstreams.health")}</dt>
          <dd><StatusBadge tone={cluster.healthCheckEnabled ? "success" : "neutral"}>
            {cluster.healthCheckEnabled ? t("common.enabled") : t("common.disabled")}
          </StatusBadge></dd>
        </div>
        <div><dt>{t("gateway.upstreams.form.healthPath")}</dt><dd className="mono">{cluster.healthCheckPath}</dd></div>
        <div><dt>{t("common.updated")}</dt><dd>{formatDateTime(cluster.updatedAt, lang)}</dd></div>
        <div><dt>{t("common.id")}</dt><dd className="mono">{cluster.id}</dd></div>
      </dl>

      <WorkspaceSection title={t("gateway.upstreams.destinations.title")}>
        {cluster.destinations.length === 0 ? <p>{t("gateway.upstreams.destinations.empty")}</p> : (
          <ul className="workspace-list">
            {cluster.destinations.map((destination) => (
              <li key={destination.id}>
                <span>
                  <span className="mono">{destination.host}:{destination.port}</span>
                  <small>{t("gateway.upstreams.destinations.weight")} {destination.weight}</small>
                </span>
                <span className="workspace-inline-actions">
                  <StatusBadge tone={destination.enabled ? "success" : "neutral"}>
                    {destination.enabled ? t("common.enabled") : t("common.disabled")}
                  </StatusBadge>
                  {canWrite ? (
                    <>
                      <Button size="small" variant="quiet" onClick={() => onEditDestination(destination)}>
                        {t("common.edit")}
                      </Button>
                      <Button size="small" variant="danger" onClick={() => onDeleteDestination(destination)}>
                        {t("common.delete")}
                      </Button>
                    </>
                  ) : null}
                </span>
              </li>
            ))}
          </ul>
        )}
        {canWrite ? (
          <div className="workspace-detail-actions">
            <Button size="small" variant="secondary" onClick={onAddDestination}>
              {t("gateway.upstreams.destinations.add")}
            </Button>
          </div>
        ) : null}
      </WorkspaceSection>
    </article>
  );
}
