import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { clientsApi, errorMessage, resourcesApi, scopesApi } from "@/api";
import type { ClientDetail } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { ClientFormDialog } from "./ClientFormDialog";
import { ClientLeaf } from "./ClientLeaf";
import { ClientSecretDialog } from "./ClientSecretDialog";
import { ClientsTableCard } from "./ClientsTableCard";

const PAGE_SIZE = 20;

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
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ client: ClientDetail | null } | null>(null);
  const [secret, setSecret] = useState<{ name: string; value: string } | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<ClientDetail | null>(null);
  const [confirmSecret, setConfirmSecret] = useState<{ id: string; hint: string } | null>(null);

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

  const resources = useQuery({
    queryKey: ["resources"],
    queryFn: resourcesApi.list,
    staleTime: 60_000,
  });
  const scopes = useQuery({
    queryKey: ["scopes"],
    queryFn: scopesApi.list,
    staleTime: 60_000,
  });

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

  const rows = clients.data?.items ?? [];

  useEffect(() => {
    if (!clients.data) {
      return;
    }

    if (!selectedId || !clients.data.items.some((client) => client.id === selectedId)) {
      setSelectedId(clients.data.items[0]?.id ?? null);
    }
  }, [clients.data, selectedId]);

  const detail = useQuery({
    queryKey: ["client", selectedId],
    queryFn: () => clientsApi.get(selectedId!),
    enabled: Boolean(selectedId),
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
      if (selectedId) {
        queryClient.invalidateQueries({ queryKey: ["client", selectedId] });
      }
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
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  return (
    <div className="page">
      <PageHeader
        title={t("clients.title")}
        subtitle={t("clients.subtitle")}
        actions={
          canWrite ? (
            <button type="button" className="btn btn-primary" onClick={() => setForm({ client: null })}>
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("clients.create")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("clients.summary.total"), value: clients.data?.total ?? "—" },
          { label: t("clients.summary.enabled"), value: counts.data?.enabled ?? "—" },
          { label: t("clients.summary.disabled"), value: counts.data?.disabled ?? "—" },
          { label: t("clients.summary.page"), value: rows.length },
        ]}
      />

      <div className="page-body">
        <ClientsTableCard
          rows={rows}
          total={clients.data?.total ?? 0}
          page={page}
          pageSize={PAGE_SIZE}
          search={search}
          type={type}
          enabled={enabled}
          selectedId={selectedId}
          onSearch={(value) => {
            setSearch(value);
            setPage(1);
          }}
          onType={setType}
          onEnabled={setEnabled}
          onPage={setPage}
          onSelect={setSelectedId}
        />

        {detail.data ? (
          <ClientLeaf
            key={detail.data.summary.id}
            client={detail.data}
            canWrite={canWrite}
            onEdit={() => setForm({ client: detail.data })}
            onCreateSecret={() => createSecret.mutate(detail.data.summary.id)}
            onRevokeSecret={(secretId, hint) => setConfirmSecret({ id: secretId, hint })}
            onDelete={() => setConfirmDelete(detail.data)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{clients.isLoading ? t("common.loading") : t("clients.empty")}</h2>
          </aside>
        )}
      </div>

      {form ? (
        <ClientFormDialog
          client={form.client}
          resources={resources.data ?? []}
          scopes={scopes.data ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved, clientSecret) => {
            setForm(null);
            setSelectedId(saved.summary.id);
            queryClient.invalidateQueries({ queryKey: ["clients"] });
            queryClient.invalidateQueries({ queryKey: ["client-counts"] });
            queryClient.invalidateQueries({ queryKey: ["client", saved.summary.id] });
            if (clientSecret) {
              setSecret({ name: saved.summary.displayName, value: clientSecret });
            }
          }}
        />
      ) : null}

      {secret ? (
        <ClientSecretDialog
          clientName={secret.name}
          secret={secret.value}
          onClose={() => setSecret(null)}
        />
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

      {confirmSecret && selectedId ? (
        <ConfirmDialog
          title={t("clients.revokeSecretConfirm")}
          message={confirmSecret.hint}
          busy={revokeSecret.isPending}
          onConfirm={() =>
            revokeSecret.mutate({ clientId: selectedId, secretId: confirmSecret.id })
          }
          onClose={() => setConfirmSecret(null)}
        />
      ) : null}
    </div>
  );
}
