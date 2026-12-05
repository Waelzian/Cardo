import { useQuery } from "@tanstack/react-query";
import { ArrowUpRight } from "lucide-react";
import { Link } from "react-router-dom";
import { overviewApi, settingsApi } from "@/panel/api";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime, formatUptime, shortDatabaseVersion } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { MetaItem, OverviewRow, OverviewSkeleton, SummaryItem } from "./OverviewParts";
import "./OverviewPage.css";

export function OverviewPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const canSettings = hasPermission(user, "platform.settings.read");
  const canUsers = hasPermission(user, "users.read");
  const canClients = hasPermission(user, "clients.read");
  const canGateway = hasPermission(user, "gateway.read");
  const canServers = hasPermission(user, "servers.read");

  const overview = useQuery({
    queryKey: ["overview"],
    queryFn: overviewApi.get,
    staleTime: 30_000,
  });

  const info = useQuery({
    queryKey: ["platform-info"],
    queryFn: settingsApi.info,
    staleTime: 30_000,
  });

  const identity = overview.data?.identity;
  const gateway = overview.data?.gateway;
  const servers = overview.data?.servers;
  const total = identity?.users ?? 0;
  const active = identity?.activeUsers ?? 0;
  const activeRatio = total === 0 ? "—" : `${Math.round((active / total) * 100)}%`;

  return (
    <div className="workspace-page overview-workspace">
      <WorkspaceHeading
        title={t("overview.title")}
        description={t("overview.subtitle")}
        actions={!user?.breakGlass && canGateway ? (
          <Link className="f-button f-button--quiet f-button--small" to="/audit/realtime">
            {t("nav.realtimeMap")}<ArrowUpRight size={16} aria-hidden="true" />
          </Link>
        ) : null}
      />

      {overview.isError && !overview.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("common.loadFailed")}</h2>
          <p>{t("overview.subtitle")}</p>
          <Button size="small" onClick={() => { void overview.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : overview.isLoading || !overview.data ? (
        <OverviewSkeleton label={t("common.loading")} />
      ) : (
        <>
          <dl className="f-summary">
            <SummaryItem label={t("overview.nodesOnline")} value={servers?.onlineServers ?? 0} />
            <SummaryItem label={t("gateway.environments.summary.deployments")} value={gateway?.deployments ?? 0} />
            <SummaryItem label={t("gateway.environments.health.healthy")} value={gateway?.healthy ?? 0} />
            <SummaryItem label={t("gateway.drift.status.open")} value={gateway?.pendingDrift ?? 0} />
          </dl>

          <div className="overview-grid">
            {!user?.breakGlass ? (
              <WorkspaceSection title={t("overview.identity")} description={t("overview.identityHint")}>
                <div className="overview-rows">
                  <OverviewRow label={t("overview.users")} value={total} to={canUsers ? "/identity/users" : undefined} />
                  <OverviewRow label={t("overview.activeUsers")} value={active} suffix={activeRatio} />
                  <OverviewRow
                    label={t("overview.groups")}
                    value={identity?.groups ?? 0}
                    to={hasPermission(user, "groups.read") ? "/identity/groups" : undefined}
                  />
                  <OverviewRow
                    label={t("overview.clients")}
                    value={identity?.clients ?? 0}
                    to={canClients ? "/identity/clients" : undefined}
                  />
                  <OverviewRow
                    label={t("overview.resources")}
                    value={identity?.resources ?? 0}
                    to={hasPermission(user, "resources.read") ? "/identity/resources" : undefined}
                  />
                </div>
              </WorkspaceSection>
            ) : null}

            {canServers ? (
              <WorkspaceSection title={t("nav.nodes")} description={t("overview.serversHint")}>
                <div className="overview-rows">
                  <OverviewRow label={t("servers.summary.total")} value={servers?.totalServers ?? 0} to="/nodes" />
                  <OverviewRow label={t("servers.summary.online")} value={servers?.onlineServers ?? 0} />
                  <OverviewRow label={t("servers.summary.offline")} value={servers?.offlineServers ?? 0} />
                  <OverviewRow
                    label={t("servers.summary.pendingApprovals")}
                    value={servers?.pendingApprovals ?? 0}
                  />
                </div>
                <div className="overview-section-foot">
                  <Link className="f-button f-button--quiet f-button--small" to="/nodes">
                    {t("overview.openServers")}<ArrowUpRight size={16} aria-hidden="true" />
                  </Link>
                </div>
              </WorkspaceSection>
            ) : null}

            {canGateway ? (
              <WorkspaceSection
                title={t("nav.gateway")}
                description={t("gateway.environments.subtitle")}
              >
                <div className="overview-rows">
                  <OverviewRow label={t("gateway.environments.summary.environments")} value={gateway?.environments ?? 0} />
                  <OverviewRow label={t("gateway.environments.summary.deployments")} value={gateway?.deployments ?? 0}
                    to="/gateway/environments" />
                  <OverviewRow label={t("gateway.environments.health.healthy")} value={gateway?.healthy ?? 0} />
                  <OverviewRow label={t("gateway.environments.health.unreachable")} value={gateway?.unreachable ?? 0} />
                  <OverviewRow label={t("gateway.drift.status.open")} value={gateway?.pendingDrift ?? 0} to="/gateway/drift" />
                  <OverviewRow label={t("gateway.certificates.status.expiring")} value={gateway?.certificatesExpiring ?? 0}
                    to="/gateway/certificates" />
                  <OverviewRow label={t("gateway.certificates.status.expired")} value={gateway?.certificatesExpired ?? 0}
                    to="/gateway/certificates" />
                </div>
              </WorkspaceSection>
            ) : null}

            <WorkspaceSection
              title={t("overview.platform")}
              description={overview.data?.product ?? "Cardo"}
            >
              <dl className="overview-meta">
                <MetaItem label={t("settings.version")} value={overview.data?.version ?? "—"} />
                <MetaItem label={t("settings.database")} value={shortDatabaseVersion(info.data?.databaseVersion)} />
                <MetaItem label={t("settings.userCount")} value={info.data?.userCount ?? total} />
                <MetaItem
                  label={t("settings.uptime")}
                  value={info.data ? formatUptime(info.data.uptimeSeconds, lang) : "—"}
                />
                <MetaItem
                  label={t("settings.issuer")}
                  value={info.data?.issuer ?? "—"}
                />
                <MetaItem
                  label={t("overview.serverTime")}
                  value={formatDateTime(overview.data?.serverTime ?? info.data?.serverTime, lang)}
                />
              </dl>
              {canSettings ? (
                <div className="overview-section-foot">
                  <Link className="f-button f-button--quiet f-button--small" to="/settings">
                    {t("overview.openSettings")}<ArrowUpRight size={16} aria-hidden="true" />
                  </Link>
                </div>
              ) : null}
            </WorkspaceSection>
          </div>
        </>
      )}
    </div>
  );
}
