import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { errorMessage, observabilityApi } from "@/panel/api";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { AlertsPanel } from "./AlertsPanel";
import { GatewayDetailSection, type ObsWindow } from "./GatewayDetailSection";
import { GatewayMetricsTable } from "./GatewayMetricsTable";
import { useGatewayLiveStream } from "./useGatewayLiveStream";
import "../../realtime/LiveObservePage.css";
import "./ObservabilityPage.css";

export function ObservabilityPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [windowKey, setWindowKey] = useState<ObsWindow>("1h");
  const [instanceId, setInstanceId] = useState("");
  const [routeDraft, setRouteDraft] = useState("");
  const [routeFilter, setRouteFilter] = useState("");

  const overview = useQuery({
    queryKey: ["observability-overview"],
    queryFn: observabilityApi.overview,
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });
  const alerts = useQuery({
    queryKey: ["observability-alerts"],
    queryFn: () => observabilityApi.alerts({ page: 1, pageSize: 15 }),
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });

  const isLive = windowKey === "live";
  const detailed = useQuery({
    queryKey: ["observability-gateway-metrics", selectedId, windowKey, instanceId, routeFilter],
    queryFn: () =>
      observabilityApi.gatewayMetrics(selectedId!, {
        window: isLive ? "15m" : windowKey,
        instanceId: instanceId || undefined,
        route: routeFilter || undefined,
      }),
    enabled: Boolean(selectedId) && !isLive,
    placeholderData: keepPreviousData,
    refetchInterval: !isLive ? 15_000 : false,
    refetchIntervalInBackground: false,
  });

  const liveStream = useGatewayLiveStream(selectedId, isLive);

  useEffect(() => {
    if (!selectedId && overview.data?.gateways.length) {
      setSelectedId(overview.data.gateways[0].deploymentId);
    }
  }, [overview.data, selectedId]);

  const collect = useMutation({
    mutationFn: async () => {
      await observabilityApi.collect();
      await observabilityApi.evaluate();
    },
    onSuccess: () => {
      notify("success", t("obs.collectDone"));
      void overview.refetch();
      void alerts.refetch();
      if (selectedId && !isLive) void detailed.refetch();
    },
    onError: (err) => notify("error", `${t("obs.collectFailed")} ${errorMessage(err)}`),
  });

  const counts = overview.data?.counts;
  const gateways = overview.data?.gateways ?? [];
  const selected = gateways.find((item) => item.deploymentId === selectedId) ?? null;

  return (
    <div className="workspace-page obs-page">
      <WorkspaceHeading
        title={t("obs.title")}
        description={t("obs.subtitle")}
        actions={
          <Button variant="quiet" busy={collect.isPending} onClick={() => collect.mutate()}>
            <RefreshCw size={17} aria-hidden="true" />{t("obs.refresh")}
          </Button>
        }
      />

      {overview.isError ? (
        <div className="f-load-error" role="alert">
          <h2>{t("obs.error.title")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={() => { void overview.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : counts ? (
        <Summary
          name="observability"
          items={[
            { label: t("obs.summary.gateways"), value: counts.gateways },
            { label: t("obs.summary.healthy"), value: counts.gatewaysHealthy },
            { label: t("obs.summary.critical"), value: counts.openCritical },
            { label: t("obs.summary.warning"), value: counts.openWarning },
            { label: t("obs.summary.certificates"), value: counts.certificatesAttention },
            { label: t("obs.summary.agentsOffline"), value: counts.agentsOffline },
          ]}
        />
      ) : (
        <SummarySkeleton label={t("common.loading")} cells={6} />
      )}

      <WorkspaceSection title={t("obs.health.title")} description={t("obs.health.subtitle")}>
        {!overview.data && overview.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={8} rows={4} />
        ) : (
          <GatewayMetricsTable
            items={gateways}
            selectedId={selectedId}
            onSelect={(id) => {
              setSelectedId(id);
              setInstanceId("");
            }}
          />
        )}
      </WorkspaceSection>

      <WorkspaceSection
        title={selected ? selected.name : t("obs.series.title")}
        description={selected ? undefined : t("obs.series.select")}
      >
        {!selected ? (
          <p className="obs-muted">{t("obs.series.select")}</p>
        ) : (
          <GatewayDetailSection
            selectedId={selected.deploymentId}
            windowKey={windowKey}
            onWindowChange={setWindowKey}
            instanceId={instanceId}
            onInstanceChange={setInstanceId}
            routeDraft={routeDraft}
            onRouteDraftChange={setRouteDraft}
            routeFilter={routeFilter}
            onApplyRoute={() => setRouteFilter(routeDraft.trim())}
            metricsData={detailed.data}
            detailedLoading={detailed.isLoading}
            liveFrames={liveStream.frames}
            liveLatest={liveStream.latest}
            liveStatus={liveStream.status}
          />
        )}
      </WorkspaceSection>

      <WorkspaceSection
        title={t("obs.alerts.title")}
        description={alerts.data ? `${alerts.data.openCritical} ${t("obs.summary.critical")} · ${alerts.data.openWarning} ${t("obs.summary.warning")}` : undefined}
      >
        {!alerts.data && alerts.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={2} rows={3} />
        ) : (
          <AlertsPanel alerts={alerts.data?.items ?? []} onViewAudit={(query) => navigate(`/audit?${query}`)} />
        )}
      </WorkspaceSection>
    </div>
  );
}
