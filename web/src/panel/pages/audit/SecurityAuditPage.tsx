import { keepPreviousData, useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { useLocation } from "react-router-dom";
import { securityAuditApi, type SecurityAuditQueryParams } from "@/panel/api";
import type { SecurityAuditEvent, SecurityAuditSource } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { AuditDetail } from "./AuditDetail";
import { AuditTable } from "./AuditTable";
import { AuditToolbar } from "./AuditToolbar";
import {
  EMPTY_AUDIT_FILTERS,
  rangeMs,
  type AuditFilters,
  type AuditRange,
} from "./auditFormat";
import "./SecurityAuditPage.css";

const PAGE_SIZE = 50;

function parseLink(search: string): { source: SecurityAuditSource; filters: AuditFilters } {
  const params = new URLSearchParams(search);
  const source = params.get("source");
  return {
    source: source === "identity" || source === "gateway" ? source : "operations",
    filters: {
      action: params.get("action") ?? "",
      actor: params.get("actor_id") ?? "",
      result: params.get("result") ?? "",
      category: params.get("category") ?? "",
      request: params.get("request_id") ?? "",
      gateway: params.get("gateway_id") ?? "",
      route: params.get("route_id") ?? "",
      reason: params.get("reason") ?? "",
    },
  };
}

export function SecurityAuditPage() {
  const { t } = useI18n();
  const location = useLocation();
  const initial = parseLink(location.search);
  const [source, setSource] = useState<SecurityAuditSource>(initial.source);
  const [range, setRange] = useState<AuditRange>("24h");
  const [windowStart, setWindowStart] = useState(
    () => new Date(Date.now() - rangeMs("24h")).toISOString(),
  );
  const [draft, setDraft] = useState<AuditFilters>(initial.filters);
  const [applied, setApplied] = useState<AuditFilters>(initial.filters);
  const [selected, setSelected] = useState<SecurityAuditEvent | null>(null);

  // 告警详情可深链到本页；导航产生新的 location.key 时按 URL 重新应用来源与过滤。
  useEffect(() => {
    const parsed = parseLink(location.search);
    setSource(parsed.source);
    setDraft(parsed.filters);
    setApplied(parsed.filters);
    setSelected(null);
  }, [location.key, location.search]);

  const sources = useQuery({
    queryKey: ["security-audit-sources"],
    queryFn: securityAuditApi.sources,
    staleTime: 30_000,
    retry: 1,
  });

  const params = useMemo<SecurityAuditQueryParams>(() => ({
    from: windowStart,
    action: applied.action.trim() || undefined,
    actor_id: applied.actor.trim() || undefined,
    result: applied.result || undefined,
    category: source === "gateway" ? undefined : applied.category || undefined,
    request_id: applied.request.trim() || undefined,
    gateway_id: source === "gateway" ? applied.gateway.trim() || undefined : undefined,
    route_id: source === "gateway" ? applied.route.trim() || undefined : undefined,
    reason: source === "gateway" ? applied.reason.trim() || undefined : undefined,
    limit: PAGE_SIZE,
  }), [applied, source, windowStart]);

  const query = useInfiniteQuery({
    queryKey: ["security-audit", source, params],
    queryFn: ({ pageParam }) => securityAuditApi.query(source, {
      ...params,
      cursor: pageParam ?? undefined,
    }),
    initialPageParam: null as string | null,
    getNextPageParam: (last) => (last.hasMore ? last.nextCursor : undefined),
    placeholderData: keepPreviousData,
    staleTime: 10_000,
  });

  const items = query.data?.pages.flatMap((page) => page.items) ?? [];
  const firstPage = query.data?.pages[0];
  const status = sources.data?.items.find((item) => item.source === source);

  function switchSource(next: SecurityAuditSource) {
    setSource(next);
    setDraft(EMPTY_AUDIT_FILTERS);
    setApplied(EMPTY_AUDIT_FILTERS);
    setSelected(null);
  }

  function switchRange(next: AuditRange) {
    setRange(next);
    setWindowStart(new Date(Date.now() - rangeMs(next)).toISOString());
  }

  function refresh() {
    void query.refetch();
    void sources.refetch();
  }

  return (
    <div className="workspace-page audit-page">
      <WorkspaceHeading
        title={t("audit.title")}
        description={t("audit.subtitle")}
        actions={
          <Button variant="quiet" onClick={refresh} busy={query.isFetching}>
            <RefreshCw size={17} aria-hidden="true" />{t("audit.refresh")}
          </Button>
        }
      />

      <FocusTabs
        ariaLabel={t("audit.title")}
        items={[
          { key: "operations", label: t("audit.tab.operations") },
          { key: "identity", label: t("audit.tab.identity") },
          { key: "gateway", label: t("audit.tab.gateway") },
        ]}
        value={source}
        onChange={switchSource}
      />

      <AuditToolbar
        source={source}
        range={range}
        draft={draft}
        loading={query.isFetching}
        exportHref={securityAuditApi.exportPath(source, params)}
        onChange={(patch) => setDraft((current) => ({ ...current, ...patch }))}
        onRange={switchRange}
        onApply={() => setApplied(draft)}
        onReset={() => {
          setDraft(EMPTY_AUDIT_FILTERS);
          setApplied(EMPTY_AUDIT_FILTERS);
        }}
      />

      {status && !status.available ? (
        <div className="audit-callout" role="status">
          <strong>{t("audit.source.unavailable")}</strong>
          <span>{t("audit.source.unavailableHint")}</span>
        </div>
      ) : source === "gateway" ? (
        <p className="audit-note">{t("audit.source.sampledHint")}</p>
      ) : null}

      {firstPage?.warnings?.length ? (
        <div className="audit-callout" role="status">
          <strong>{t("common.loadFailed")}</strong>
          <span>{firstPage.warnings.join(" · ")}</span>
        </div>
      ) : null}

      {query.isError ? (
        <div className="f-load-error" role="alert">
          <h2>{t("audit.error.title")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={() => { void query.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : !query.data && query.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={7} rows={6} />
      ) : (
        <AuditTable items={items} onSelect={setSelected} />
      )}

      <footer className="audit-foot">
        <span>
          {t("audit.loaded", { count: items.length })}
          {firstPage ? ` · ${t("audit.source.retention", { days: firstPage.retentionDays })}` : ""}
        </span>
        {query.hasNextPage && (
          <Button
            variant="secondary"
            size="small"
            busy={query.isFetchingNextPage}
            onClick={() => { void query.fetchNextPage(); }}
          >
            {t("audit.loadMore")}
          </Button>
        )}
      </footer>

      {selected && (
        <AuditDetail event={selected} onClose={() => setSelected(null)} />
      )}
    </div>
  );
}
