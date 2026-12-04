import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { overviewApi, serversApi } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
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
import { isOnline } from "./serverFormat";
import "../identity/shared/IdentityWorkspace.css";
import "./ServersWorkspace.css";

export function ServersPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "servers.write");
  const canBatch = hasPermission(user, "servers.operate");
  const canOverview = hasPermission(user, "platform.read");

  const [search, setSearch] = useState("");
  const [tag, setTag] = useState("");
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [batchOpen, setBatchOpen] = useState(false);
  const [form, setForm] = useState<{ server: Server | null } | null>(null);
  const [enroll, setEnroll] = useState<{ server: Server } | null>(null);

  const list = useQuery({
    queryKey: ["servers-list", tag],
    queryFn: () => serversApi.list({ tag: tag || undefined, limit: 100 }),
    refetchInterval: 20_000,
  });

  // 标签下拉需要完整集合；与服务器列表解耦并缓存，避免页面筛选改变可选标签。
  const tagSource = useQuery({
    queryKey: ["servers-tags"],
    queryFn: () => serversApi.listAll(),
    staleTime: 5 * 60_000,
  });

  const overview = useQuery({
    queryKey: ["overview"],
    queryFn: overviewApi.get,
    enabled: canOverview,
    staleTime: 30_000,
  });

  const rows = useMemo(() => {
    const items = list.data?.items ?? [];
    const needle = search.trim().toLowerCase();

    if (!needle) {
      return items;
    }

    return items.filter((server) => [
      server.name,
      server.hostname ?? "",
      server.displayAddress ?? "",
      ...server.tags,
    ].some((value) => value.toLowerCase().includes(needle)));
  }, [list.data, search]);

  const tags = useMemo(() => {
    const all = new Set<string>();
    for (const server of tagSource.data ?? []) {
      for (const value of server.tags) {
        all.add(value);
      }
    }

    return [...all].sort((left, right) => left.localeCompare(right));
  }, [tagSource.data]);

  const total = list.data?.items.length ?? 0;
  const online = (list.data?.items ?? []).filter(isOnline).length;
  const pending = canOverview ? overview.data?.servers.pendingApprovals ?? 0 : null;

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["servers-list"] });
    queryClient.invalidateQueries({ queryKey: ["servers-tags"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
  };

  const summary = [
    { label: t("servers.summary.total"), value: total },
    { label: t("servers.summary.online"), value: online },
    { label: t("servers.summary.offline"), value: total - online },
    { label: t("servers.summary.pendingApprovals"), value: pending ?? "—" },
  ];

  return (
    <div className="identity-workspace servers-workspace">
      <WorkspaceHeading
        title={t("servers.title")}
        description={t("servers.subtitle")}
        actions={canWrite ? (
          <Button variant="primary" onClick={() => setForm({ server: null })}>
            <Plus size={17} aria-hidden="true" />{t("servers.new")}
          </Button>
        ) : null}
      />

      {list.isLoading ? (
        <SummarySkeleton label={t("common.loading")} />
      ) : (
        <dl className="f-summary">
          {summary.map((item) => (
            <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>
          ))}
        </dl>
      )}

      <div className="identity-toolbar">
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
        <span className="identity-toolbar-count">
          {t("servers.batch.selectedCount", { count: selected.size })} · {rows.length} {t("servers.searchCount")}
        </span>
        <Button size="small" variant="quiet" onClick={() => navigate("/servers/tasks")}>
          {t("servers.batch.tasks")}
        </Button>
        <Button size="small" variant="quiet" onClick={() => navigate("/servers/alerts")}>
          {t("alert.title")}
        </Button>
        <Button size="small" variant="quiet" onClick={() => navigate("/servers/agent-updates")}>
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
            onOpen={(id) => navigate(`/servers/${id}`)}
            onEdit={(server) => setForm({ server })}
            onEnroll={(server) => setEnroll({ server })}
          />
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
            navigate(`/servers/tasks/${taskId}`);
          }}
        />
      ) : null}
    </div>
  );
}
