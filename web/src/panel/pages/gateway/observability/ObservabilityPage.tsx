import { useMutation, useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { errorMessage, observabilityApi } from "@/panel/api";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { TimeSeriesChart } from "@/shared/components/ui/TimeSeriesChart";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatRate } from "./observabilityFormat";
import { AlertsPanel } from "./AlertsPanel";
import { GatewayMetricsTable } from "./GatewayMetricsTable";
import "./ObservabilityPage.css";

export function ObservabilityPage() {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const overview = useQuery({
    queryKey: ["observability-overview"],
    queryFn: observabilityApi.overview,
    refetchInterval: 30_000,
  });
  const alerts = useQuery({
    queryKey: ["observability-alerts"],
    queryFn: () => observabilityApi.alerts({ page: 1, pageSize: 20 }),
    refetchInterval: 30_000,
  });
  const series = useQuery({
    queryKey: ["observability-series", selectedId],
    queryFn: () => observabilityApi.series(selectedId!, 24),
    enabled: Boolean(selectedId),
    staleTime: 30_000,
  });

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
      if (selectedId) {
        void series.refetch();
      }
    },
    onError: (err) => notify("error", `${t("obs.collectFailed")} ${errorMessage(err)}`),
  });

  const counts = overview.data?.counts;
  const gateways = overview.data?.gateways ?? [];
  const selected = gateways.find((item) => item.deploymentId === selectedId) ?? null;
  const points = series.data?.items ?? [];
  const times = points.map((point) => Date.parse(point.bucketAt));
  const chartSeries = [
    {
      id: "requests",
      label: t("obs.series.requests"),
      values: points.map((point) => point.requests),
      tone: "ink" as const,
      format: (value: number) => formatRate(value),
    },
    {
      id: "denied",
      label: t("obs.series.denied"),
      values: points.map((point) => point.denied),
      tone: "accent" as const,
      format: (value: number) => formatRate(value),
    },
  ];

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
        {overview.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={8} rows={4} />
        ) : (
          <GatewayMetricsTable items={gateways} selectedId={selectedId} onSelect={setSelectedId} />
        )}
      </WorkspaceSection>

      <WorkspaceSection
        title={t("obs.series.title")}
        description={selected ? selected.name : t("obs.series.select")}
      >
        {!selected ? (
          <p className="obs-muted">{t("obs.series.select")}</p>
        ) : series.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={2} rows={2} />
        ) : points.length === 0 ? (
          <p className="obs-muted">{t("obs.series.empty")}</p>
        ) : (
          <div className="obs-chart">
            <div className="obs-chart-legend">
              <span><i className="obs-swatch obs-swatch--c-ink" />{t("obs.series.requests")}</span>
              <span><i className="obs-swatch obs-swatch--accent" />{t("obs.series.denied")}</span>
            </div>
            <TimeSeriesChart
              times={times}
              series={chartSeries}
              maxGapMs={5 * 60_000}
              ariaLabel={`${t("obs.series.title")}。${t("obs.series.requests")} / ${t("obs.series.denied")}`}
              axisLabels={[t("obs.series.axisStart"), t("obs.series.axisMid"), t("obs.series.axisNow")]}
              formatTime={(time) => new Date(time).toLocaleTimeString(
                lang === "zh" ? "zh-CN" : "en-GB",
                { hour: "2-digit", minute: "2-digit" },
              )}
              formatTick={(value) => formatRate(value)}
            />
          </div>
        )}
      </WorkspaceSection>

      <WorkspaceSection
        title={t("obs.alerts.title")}
        description={alerts.data
          ? `${alerts.data.openCritical} ${t("obs.summary.critical")} · ${alerts.data.openWarning} ${t("obs.summary.warning")}`
          : undefined}
      >
        {alerts.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={2} rows={3} />
        ) : (
          <AlertsPanel
            alerts={alerts.data?.items ?? []}
            onViewAudit={(query) => navigate(`/security-audit?${query}`)}
          />
        )}
      </WorkspaceSection>
    </div>
  );
}
