import { keepPreviousData, useInfiniteQuery, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { serversApi } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Checkbox, Input, Select } from "@/shared/components/ui/FormControls";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { BatchCommandDialog } from "./BatchCommandDialog";
import { ServerEnrollDialog } from "./ServerEnrollDialog";
import { ServerFormDialog } from "./ServerFormDialog";
import { ServersTable } from "./ServersTable";
import "../identity/shared/IdentityWorkspace.css";
import "./ServersWorkspace.css";

const PAGE_SIZE = 50;

export function ServersPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "servers.write");
  const canBatch = hasPermission(user, "servers.operate");

  const [search, setSearch] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [tag, setTag] = useState("");
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [batchOpen, setBatchOpen] = useState(false);
  const [form, setForm] = useState<{ server: Server | null } | null>(null);
  const [enroll, setEnroll] = useState<{ server: Server } | null>(null);

  // 搜索走服务端 q 参数；输入停顿 300ms 再发请求，避免每敲一个字都翻页。
  useEffect(() => {
    const timer = window.setTimeout(() => setAppliedSearch(search.trim()), 300);
    return () => window.clearTimeout(timer);
  }, [search]);

  const list = useInfiniteQuery({
    queryKey: ["servers-list", tag, appliedSearch],
    queryFn: ({ pageParam }) => serversApi.list({
      tag: tag || undefined,
      q: appliedSearch || undefined,
      limit: PAGE_SIZE,
      cursor: pageParam ?? undefined,
    }),
    initialPageParam: null as string | null,
    getNextPageParam: (last) => last.nextCursor ?? undefined,
    placeholderData: keepPreviousData,
    refetchInterval: 20_000,
  });

  // 摘要来自数据库聚合，不受当前页与筛选影响。
  const summaryQuery = useQuery({
    queryKey: ["servers-summary"],
    queryFn: serversApi.summary,
    refetchInterval: 20_000,
  });

  // 标签下拉需要完整集合；与服务器列表解耦并缓存，避免页面筛选改变可选标签。
  const tagSource = useQuery({
    queryKey: ["servers-tags"],
    queryFn: () => serversApi.listAll(),
    staleTime: 5 * 60_000,
  });

  const rows = useMemo(
    () => list.data?.pages.flatMap((page) => page.items) ?? [],
    [list.data],
  );

  const tags = useMemo(() => {
    const all = new Set<string>();
    for (const server of tagSource.data ?? []) {
      for (const value of server.tags) {
        all.add(value);
      }
    }

    return [...all].sort((left, right) => left.localeCompare(right));
  }, [tagSource.data]);

  const summaryData = summaryQuery.data;

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["servers-list"] });
    queryClient.invalidateQueries({ queryKey: ["servers-summary"] });
    queryClient.invalidateQueries({ queryKey: ["servers-tags"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
  };

  const summary = [
    { label: t("servers.summary.total"), value: summaryData?.total ?? "—" },
    { label: t("servers.summary.online"), value: summaryData?.online ?? "—" },
    { label: t("servers.summary.offline"), value: summaryData?.offline ?? "—" },
    { label: t("servers.summary.degraded"), value: summaryData?.degraded ?? "—" },
    { label: t("servers.summary.pendingApprovals"), value: summaryData?.pendingApprovals ?? "—" },
  ];

  return (
    <div className="workspace-page servers-workspace">
      <WorkspaceHeading
        title={t("servers.title")}
        description={t("servers.subtitle")}
        actions={canWrite ? (
          <Button variant="primary" onClick={() => setForm({ server: null })}>
            <Plus size={17} aria-hidden="true" />{t("servers.new")}
          </Button>
        ) : null}
      />

      {list.isLoading || summaryQuery.isLoading ? (
        <SummarySkeleton label={t("common.loading")} />
      ) : (
        <Summary items={summary} name="servers" />
      )}

      <div className="workspace-toolbar">
        <Input
          type="search"
          value={search}
          placeholder={t("servers.search")}
          aria-label={t("servers.search")}
          onChange={(event) => setSearch(event.target.value)}
        />
        <Select
          value={tag}
          aria-label={t("servers.batch.tagFilter")}
          onChange={(event) => setTag(event.target.value)}
        >
          <option value="">{t("servers.batch.allTags")}</option>
          {tags.map((value) => <option key={value} value={value}>{value}</option>)}
        </Select>
        {canBatch ? (
          <label className="f-check-option">
            <Checkbox
              checked={rows.length > 0 && rows.every((server) => selected.has(server.id))}
              onChange={(event) => {
                setSelected((current) => {
                  const next = new Set(current);
                  for (const server of rows) {
                    if (event.target.checked) {
                      next.add(server.id);
                    } else {
                      next.delete(server.id);
                    }
                  }

                  return next;
                });
              }}
            />
            <span>{t("servers.batch.selectAll")}</span>
          </label>
        ) : null}
        <span className="workspace-toolbar-count">
          {t("servers.batch.selectedCount", { count: selected.size })} · {rows.length} {t("servers.searchCount")}
        </span>
        <Button size="small" variant="quiet" onClick={() => navigate("/nodes/tasks")}>
          {t("servers.batch.tasks")}
        </Button>
        <Button size="small" variant="quiet" onClick={() => navigate("/nodes/alerts")}>
          {t("alert.title")}
        </Button>
        <Button size="small" variant="quiet" onClick={() => navigate("/nodes/agent-updates")}>
          {t("servers.updates.title")}
        </Button>
        {canBatch ? (
          <Button
            size="small"
            variant="primary"
            disabled={selected.size === 0 && !tag}
            onClick={() => setBatchOpen(true)}
          >
            {t("servers.batch.open")}
          </Button>
        ) : null}
      </div>

      <section aria-label={t("servers.title")} aria-busy={list.isFetching}>
        {list.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={6} />
        ) : list.isError && !list.data ? (
          <div className="f-load-error" role="alert">
            <h2>{t("servers.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : (
          <>
            <ServersTable
              rows={rows}
              canWrite={canWrite}
              canBatch={canBatch}
              selected={selected}
              onToggle={(id) => setSelected((current) => {
                const next = new Set(current);
                next.has(id) ? next.delete(id) : next.add(id);
                return next;
              })}
              onOpen={(id) => navigate(`/nodes/${id}`)}
              onEdit={(server) => setForm({ server })}
              onEnroll={(server) => setEnroll({ server })}
            />
            {list.hasNextPage ? (
              <div className="workspace-inline-actions">
                <Button
                  size="small"
                  variant="quiet"
                  disabled={list.isFetchingNextPage}
                  onClick={() => { void list.fetchNextPage(); }}
                >
                  {list.isFetchingNextPage ? t("common.loading") : t("servers.loadMore")}
                </Button>
              </div>
            ) : null}
          </>
        )}
      </section>

      {form ? (
        <ServerFormDialog
          server={form.server}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            const created = form.server === null;
            setForm(null);
            invalidate();
            if (created) {
              setEnroll({ server: saved });
            }
          }}
        />
      ) : null}

      {enroll ? (
        <ServerEnrollDialog server={enroll.server} onClose={() => setEnroll(null)} />
      ) : null}

      {batchOpen ? (
        <BatchCommandDialog
          serverIds={[...selected]}
          tag={tag || null}
          onClose={() => setBatchOpen(false)}
          onCreated={(taskId) => {
            setBatchOpen(false);
            setSelected(new Set());
            navigate(`/nodes/tasks/${taskId}`);
          }}
        />
      ) : null}
    </div>
  );
}
