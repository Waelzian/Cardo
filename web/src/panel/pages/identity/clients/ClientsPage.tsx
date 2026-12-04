import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { clientsApi, errorMessage, resourcesApi, scopesApi } from "@/panel/api";
import type { ClientDetail } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { ClientDetailView } from "./ClientDetailView";
import { ClientFormDialog } from "./ClientFormDialog";
import { ClientSecretDialog } from "./ClientSecretDialog";
import { ClientsTable, ClientsToolbar } from "./ClientsTable";
import "../shared/IdentityWorkspace.css";

const PAGE_SIZE = 20;
type View = { kind: "list" } | { kind: "detail"; id: string };

export function ClientsPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "clients.write");

  const [search, setSearch] = useState("");
  const [type, setType] = useState("all");
  const [enabled, setEnabled] = useState("all");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ client: ClientDetail | null } | null>(null);
  const [secret, setSecret] = useState<{ name: string; value: string } | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<ClientDetail | null>(null);
  const [confirmSecret, setConfirmSecret] = useState<{ id: string; hint: string } | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);

  const debouncedSearch = useDebouncedValue(search.trim(), 250);

  useEffect(() => {
    setPage(1);
  }, [debouncedSearch, type, enabled]);

  const clients = useQuery({
    queryKey: ["clients", { search: debouncedSearch, type, enabled, page }],
    queryFn: () =>
      clientsApi.list({
        search: debouncedSearch || undefined,
        type: type === "all" ? undefined : type,
        enabled: enabled === "all" ? undefined : enabled === "true",
        page,
        pageSize: PAGE_SIZE,
      }),
    placeholderData: keepPreviousData,
  });

  const resources = useQuery({ queryKey: ["resources"], queryFn: resourcesApi.list, staleTime: 60_000 });
  const scopes = useQuery({ queryKey: ["scopes"], queryFn: scopesApi.list, staleTime: 60_000 });

  const counts = useQuery({
    queryKey: ["client-counts"],
    queryFn: async () => {
      const [enabledRows, disabledRows] = await Promise.all([
        clientsApi.list({ enabled: true, pageSize: 1 }),
        clientsApi.list({ enabled: false, pageSize: 1 }),
      ]);
      return { enabled: enabledRows.total, disabled: disabledRows.total };
    },
    staleTime: 30_000,
  });

  const detailId = view.kind === "detail" ? view.id : null;
  const detail = useQuery({
    queryKey: ["client", detailId],
    queryFn: () => clientsApi.get(detailId!),
    enabled: Boolean(detailId),
  });

  const createSecret = useMutation({
    mutationFn: (id: string) => clientsApi.createSecret(id),
    onSuccess: (result, id) => {
      const name = detail.data?.summary.displayName ?? id;
      setSecret({ name, value: result.clientSecret });
      queryClient.invalidateQueries({ queryKey: ["client", id] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const revokeSecret = useMutation({
    mutationFn: ({ clientId, secretId }: { clientId: string; secretId: string }) =>
      clientsApi.revokeSecret(clientId, secretId),
    onSuccess: () => {
      notify("success", t("clients.secretRevoked"));
      if (detailId) queryClient.invalidateQueries({ queryKey: ["client", detailId] });
      setConfirmSecret(null);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const remove = useMutation({
    mutationFn: (id: string) => clientsApi.remove(id),
    onSuccess: () => {
      notify("success", t("clients.deleted"));
      queryClient.invalidateQueries({ queryKey: ["clients"] });
      queryClient.invalidateQueries({ queryKey: ["client-counts"] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
      setConfirmDelete(null);
      if (view.kind === "detail") move({ kind: "list" });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    pane.current.focus({ preventScroll: true });
  }, [view]);

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    setView(next);
  }

  const rows = clients.data?.items ?? [];
  const total = clients.data?.total ?? 0;
  const summary = [
    { label: t("clients.summary.total"), value: clients.data?.total ?? "—" },
    { label: t("clients.summary.enabled"), value: counts.data?.enabled ?? "—" },
    { label: t("clients.summary.disabled"), value: counts.data?.disabled ?? "—" },
    { label: t("clients.summary.page"), value: rows.length },
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("clients.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : detail.data ? (
          <ClientDetailView
            key={detail.data.summary.id}
            client={detail.data}
            canWrite={canWrite}
            onBack={() => move({ kind: "list" })}
            onEdit={() => setForm({ client: detail.data })}
            onCreateSecret={() => createSecret.mutate(detail.data.summary.id)}
            onRevokeSecret={(secretId, hint) => setConfirmSecret({ id: secretId, hint })}
            onDelete={() => setConfirmDelete(detail.data)}
          />
        ) : (
          <DetailSkeleton label={t("common.loading")} />
        )
      ) : (
        <>
          <WorkspaceHeading
            title={t("clients.title")}
            description={t("clients.subtitle")}
            actions={canWrite && (
              <Button variant="primary" onClick={() => setForm({ client: null })}>
                <Plus size={17} aria-hidden="true" />{t("clients.create")}
              </Button>
            )}
          />
          <dl className="f-summary">
            {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
          </dl>
          <ClientsToolbar
            search={search}
            type={type}
            enabled={enabled}
            total={total}
            onSearch={(value) => { setSearch(value); setPage(1); }}
            onType={setType}
            onEnabled={setEnabled}
          />
          <section aria-label={t("clients.title")} aria-busy={clients.isFetching}>
            <ClientsTable
              rows={rows}
              loading={clients.isLoading}
              error={clients.isError && rows.length === 0}
              onRetry={() => { void clients.refetch(); }}
              onSelect={(id) => move({ kind: "detail", id })}
              onCreate={canWrite ? () => setForm({ client: null }) : undefined}
            />
            {total > PAGE_SIZE && (
              <div className="identity-list-foot">
                <Pagination page={page} pageSize={PAGE_SIZE} total={total} onPage={setPage} />
              </div>
            )}
          </section>
        </>
      )}

      {form ? (
        <ClientFormDialog
          client={form.client}
          resources={resources.data ?? []}
          scopes={scopes.data ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved, clientSecret) => {
            setForm(null);
            queryClient.invalidateQueries({ queryKey: ["clients"] });
            queryClient.invalidateQueries({ queryKey: ["client-counts"] });
            queryClient.invalidateQueries({ queryKey: ["client", saved.summary.id] });
            if (clientSecret) setSecret({ name: saved.summary.displayName, value: clientSecret });
            move({ kind: "detail", id: saved.summary.id });
          }}
        />
      ) : null}

      {secret ? (
        <ClientSecretDialog clientName={secret.name} secret={secret.value} onClose={() => setSecret(null)} />
      ) : null}

      {confirmDelete ? (
        <ConfirmDialog
          title={t("clients.deleteConfirm")}
          message={confirmDelete.summary.displayName}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirmDelete.summary.id)}
          onClose={() => setConfirmDelete(null)}
        />
      ) : null}

      {confirmSecret && detailId ? (
        <ConfirmDialog
          title={t("clients.revokeSecretConfirm")}
          message={confirmSecret.hint}
          busy={revokeSecret.isPending}
          onConfirm={() => revokeSecret.mutate({ clientId: detailId, secretId: confirmSecret.id })}
          onClose={() => setConfirmSecret(null)}
        />
      ) : null}
    </div>
  );
}
