import { useQuery } from "@tanstack/react-query";
import { ArrowUpRight } from "lucide-react";
import { Link } from "react-router-dom";
import { clustersApi } from "@/panel/api";
import type { GatewayRoute } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { RouteAuthStage, RouteEntryStage, RoutePluginStage } from "./RoutePipelineStages";
import { RouteUpstreamStage } from "./RouteUpstreamStage";

export function RoutePipelineView({ route }: { route: GatewayRoute }) {
  const { t } = useI18n();
  const cluster = useQuery({
    queryKey: ["gateway-cluster", route.upstreamClusterId],
    queryFn: () => clustersApi.get(route.upstreamClusterId!),
    enabled: Boolean(route.upstreamClusterId),
    staleTime: 30_000,
  });
  const clusterList = useQuery({
    queryKey: ["gateway-clusters", "pipeline", route.deploymentId],
    queryFn: () => clustersApi.list(route.deploymentId, { pageSize: 100 }),
    enabled: route.trafficSplit.rules.length > 0,
    staleTime: 30_000,
  });

  const clusterNames = new Map<string, string>();
  for (const item of clusterList.data?.items ?? []) {
    clusterNames.set(item.id, item.name);
  }
  if (route.upstreamClusterId && route.upstreamClusterName) {
    clusterNames.set(route.upstreamClusterId, route.upstreamClusterName);
  }

  return (
    <WorkspaceSection
      title={t("gateway.routes.pipeline.title")}
      actions={
        <Link
          className="f-button f-button--quiet f-button--small"
          to={`/apps/deployments/${route.applicationId}`}
        >
          {t("gateway.routes.pipeline.openApplication")}
          <ArrowUpRight size={15} aria-hidden="true" />
        </Link>
      }
    >
      <div className="routes-pipeline">
        <RouteEntryStage route={route} />
        <RouteAuthStage route={route} />
        <RoutePluginStage route={route} />
        <RouteUpstreamStage
          route={route}
          cluster={cluster.data ?? null}
          clusterNames={clusterNames}
          loading={cluster.isLoading || clusterList.isLoading}
          failed={cluster.isError}
        />
      </div>
    </WorkspaceSection>
  );
}
