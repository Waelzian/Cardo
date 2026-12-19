import { useQuery } from "@tanstack/react-query";
import { ArrowUpRight } from "lucide-react";
import { Link } from "react-router-dom";
import { appsApi, overviewApi, settingsApi } from "@/panel/api";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime, formatUptime, shortDatabaseVersion } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { BuildVersion, MetaItem, OverviewRow, OverviewSkeleton, SituationCard } from "./OverviewParts";
import { OverviewTopology } from "./OverviewTopology";
import { collectDeployments } from "./useTopologyData";
import "./OverviewPage.css";

export function OverviewPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const canSettings = hasPermission(user, "platform.settings.read");
  const canUsers = hasPermission(user, "users.read");
  const canClients = hasPermission(user, "clients.read");
  const canGateway = hasPermission(user, "gateway.read");
  const canCertificates = hasPermission(user, "certificates.read");
  const canServers = hasPermission(user, "servers.read");
  const canApps = hasPermission(user, "apps.read");

  const overview = useQuery({
    queryKey: ["overview"],
    queryFn: overviewApi.get,
    staleTime: 30_000,
  });

  // 与拓扑图共用缓存键和查询函数，避免重复请求。
  const appDeployments = useQuery({
    queryKey: ["overview-topology", "deployments"],
    queryFn: collectDeployments,
    enabled: canApps,
    staleTime: 30_000,
  });

  // 运行数按状态单独取 total，避免只统计列表首页（50 条）而截断。
  const runningDeployments = useQuery({
    queryKey: ["app-deployments", "overview-running"],
    queryFn: () => appsApi.deployments.list({ status: "running", pageSize: 1 }),
    enabled: canApps,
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

  const appsTotal = appDeployments.data?.length ?? 0;
  const appsRunning = runningDeployments.data?.total ?? 0;
  const nodesTotal = servers?.totalServers ?? 0;
  const nodesOnline = servers?.onlineServers ?? 0;
  const gatewaysTotal = gateway?.deployments ?? 0;
  const gatewaysHealthy = gateway?.healthy ?? 0;
  const driftCount = gateway?.pendingDrift ?? 0;
  const gatewayAttention = (gateway?.unreachable ?? 0) > 0;

  return (
    <div className="workspace-page overview-workspace">
      <WorkspaceHeading
        title={t("overview.title")}
        description={t("overview.subtitle")}
        actions={!user?.breakGlass && canGateway ? (
          <Link className="f-button f-button--quiet f-button--small" to="/observe/realtime">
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
          <div className="overview-situation m-stagger">
            {canServers ? (
              <SituationCard
                index={0}
                label={t("overview.situation.nodes")}
                value={nodesOnline}
                hint={t("overview.situation.nodesHint", { total: nodesTotal, offline: servers?.offlineServers ?? 0 })}
                tone={nodesTotal > 0 && nodesOnline === 0 ? "danger" : nodesOnline < nodesTotal ? "warn" : "ok"}
                to="/nodes"
              />
            ) : null}
            {canGateway ? (
              <SituationCard
                index={1}
                label={t("overview.situation.gateways")}
                value={gatewaysHealthy}
                hint={t("overview.situation.gatewaysHint", { total: gatewaysTotal })}
                tone={gatewayAttention ? "danger" : gatewaysHealthy < gatewaysTotal ? "warn" : "ok"}
                to="/gateway/registry"
              />
            ) : null}
            {canApps ? (
              <SituationCard
                index={2}
                label={t("overview.situation.apps")}
                value={appsRunning}
                hint={t("overview.situation.appsHint", { total: appsTotal })}
                tone={appsTotal > 0 && appsRunning === 0 ? "danger" : appsRunning < appsTotal ? "warn" : "ok"}
                to="/apps/deployments"
              />
            ) : null}
            {canGateway ? (
              <SituationCard
                index={3}
                label={t("overview.situation.drift")}
                value={driftCount}
                hint={t(driftCount > 0 ? "overview.situation.driftOpen" : "overview.situation.driftClean")}
                tone={driftCount > 0 ? "warn" : "ok"}
                to="/gateway/drift"
              />
            ) : null}
          </div>

          <WorkspaceSection
            className="overview-topology-section"
            title={t("overview.topology.title")}
            description={t("overview.topology.hint2")}
          >
            <OverviewTopology canGateway={canGateway} canServers={canServers} canApps={canApps} />
          </WorkspaceSection>

          <div className="overview-grid">
            {!user?.breakGlass ? (
              <WorkspaceSection className="overview-panel" title={t("overview.identity")} description={t("overview.identityHint")}>
                <div className="overview-rows">
                  <OverviewRow label={t("overview.users")} value={total} to={canUsers ? "/identity/users" : undefined} />
                  <OverviewRow label={t("overview.activeUsers")} value={active} suffix={activeRatio} />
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
              <WorkspaceSection className="overview-panel" title={t("nav.nodes")} description={t("overview.serversHint")}>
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
                className="overview-panel"
                title={t("nav.gateway")}
                description={t("gateway.registry.subtitle")}
              >
                <div className="overview-rows">
                  <OverviewRow label={t("gateway.environments.summary.deployments")} value={gateway?.deployments ?? 0}
                    to="/gateway/registry" />
                  <OverviewRow label={t("gateway.environments.health.healthy")} value={gateway?.healthy ?? 0} />
                  <OverviewRow label={t("gateway.environments.health.unreachable")} value={gateway?.unreachable ?? 0} />
                  <OverviewRow label={t("gateway.drift.status.open")} value={gateway?.pendingDrift ?? 0} to="/gateway/drift" />
                </div>
              </WorkspaceSection>
            ) : null}

            {canCertificates ? (
              <WorkspaceSection
                className="overview-panel"
                title={t("nav.certificates")}
                description={t("certificates.subtitle")}
              >
                <div className="overview-rows">
                  <OverviewRow label={t("gateway.certificates.status.expiring")} value={gateway?.certificatesExpiring ?? 0}
                    to="/certificates" />
                  <OverviewRow label={t("gateway.certificates.status.expired")} value={gateway?.certificatesExpired ?? 0}
                    to="/certificates" />
                </div>
              </WorkspaceSection>
            ) : null}

            <WorkspaceSection
              className="overview-panel overview-panel--wide"
              title={t("overview.platform")}
              description={overview.data?.product ?? "Cardo"}
            >
              <dl className="overview-meta">
                <MetaItem label={t("settings.version")} value={<BuildVersion value={overview.data?.version ?? "—"} />} />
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
