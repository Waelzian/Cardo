import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { overviewApi, serversApi } from "@/api";
import type { Server } from "@/api/types";
import { WorkspaceHeading } from "@/components/layout/FocusWorkspace";
import { Button } from "@/components/ui/Button";
import { SummarySkeleton, TableSkeleton } from "@/components/ui/Feedback";
import { Input } from "@/components/ui/FormControls";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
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
  const canOverview = hasPermission(user, "platform.read");

  const [search, setSearch] = useState("");
  const [form, setForm] = useState<{ server: Server | null } | null>(null);
  const [enroll, setEnroll] = useState<{ server: Server } | null>(null);

  const list = useQuery({
    queryKey: ["servers-list"],
    queryFn: () => serversApi.list(),
    refetchInterval: 20_000,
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

  const total = list.data?.items.length ?? 0;
  const online = (list.data?.items ?? []).filter(isOnline).length;
  const pending = canOverview ? overview.data?.servers.pendingApprovals ?? 0 : null;

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["servers-list"] });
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
        <span className="identity-toolbar-count">
          {rows.length} {t("servers.searchCount")}
        </span>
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
    </div>
  );
}
