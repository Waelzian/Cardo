import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { errorMessage, resourcesApi, scopesApi } from "@/api";
import type { ResourceDetail, ScopeInfo } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { ResourceFormDialog } from "./ResourceFormDialog";
import { ResourceLeaf } from "./ResourceLeaf";
import { ScopeFormDialog } from "./ScopeFormDialog";

export function ResourcesPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "resources.write");

  const [search, setSearch] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ resource: ResourceDetail | null } | null>(null);
  const [scopeForm, setScopeForm] = useState<{ scope: ScopeInfo | null } | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<ResourceDetail | null>(null);
  const [confirmScope, setConfirmScope] = useState<ScopeInfo | null>(null);

  const resources = useQuery({
    queryKey: ["resources"],
    queryFn: resourcesApi.list,
    staleTime: 30_000,
  });

  const rows = (resources.data ?? []).filter((resource) => {
    const needle = search.trim().toLowerCase();
    return !needle
      || resource.identifier.toLowerCase().includes(needle)
      || resource.displayName.toLowerCase().includes(needle);
  });
  const selected = rows.find((resource) => resource.id === selectedId) ?? rows[0] ?? null;

  useEffect(() => {
    if (!selectedId && rows[0]) {
      setSelectedId(rows[0].id);
    }
  }, [rows, selectedId]);

  const detail = useQuery({
    queryKey: ["resource", selected?.id],
    queryFn: () => resourcesApi.get(selected!.id),
    enabled: Boolean(selected),
  });

  function refresh() {
    queryClient.invalidateQueries({ queryKey: ["resources"] });
    queryClient.invalidateQueries({ queryKey: ["resource"] });
    queryClient.invalidateQueries({ queryKey: ["scopes"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
  }

  const remove = useMutation({
    mutationFn: (id: string) => resourcesApi.remove(id),
    onSuccess: () => {
      notify("success", t("resources.deleted"));
      refresh();
      setConfirmDelete(null);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const removeScope = useMutation({
    mutationFn: (id: string) => scopesApi.remove(id),
    onSuccess: () => {
      notify("success", t("resources.scopeDeleted"));
      refresh();
      setConfirmScope(null);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const all = resources.data ?? [];
  const enabled = all.filter((resource) => resource.enabled).length;
  const scopeTotal = all.reduce((sum, resource) => sum + resource.scopeCount, 0);
  const clientTotal = all.reduce((sum, resource) => sum + resource.clientCount, 0);

  return (
    <div className="page">
      <PageHeader
        title={t("resources.title")}
        subtitle={t("resources.subtitle")}
        actions={
          canWrite ? (
            <button type="button" className="btn btn-primary" onClick={() => setForm({ resource: null })}>
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("resources.create")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("resources.summary.total"), value: all.length },
          { label: t("resources.summary.enabled"), value: enabled },
          { label: t("resources.summary.scopes"), value: scopeTotal },
          { label: t("resources.summary.clients"), value: clientTotal },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("resources.title")}>
          <div className="table-toolbar">
            <label className="field field-search">
              <span className="sr-only">{t("resources.searchPlaceholder")}</span>
              <input
                id="page-search"
                type="search"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                placeholder={t("resources.searchPlaceholder")}
              />
            </label>
            <span className="toolbar-count tnum">
              {rows.length} {t("common.rows")}
            </span>
          </div>

          {rows.length === 0 ? (
            <div className="table-empty">
              <h2>{t("resources.empty")}</h2>
            </div>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>{t("resources.identifier")}</th>
                    <th>{t("common.name")}</th>
                    <th>{t("common.status")}</th>
                    <th>{t("resources.scopeCount")}</th>
                    <th>{t("resources.clientCount")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((resource) => (
                    <tr
                      key={resource.id}
                      className={`is-clickable${resource.id === selected?.id ? " is-selected" : ""}`}
                      onClick={() => setSelectedId(resource.id)}
                    >
                      <td className="mono cell-strong">{resource.identifier}</td>
                      <td>{resource.displayName}</td>
                      <td>
                        <span className={`status status--${resource.enabled ? "active" : "disabled"}`}>
                          <i aria-hidden="true" />
                          {resource.enabled ? t("common.enabled") : t("common.disabled")}
                        </span>
                      </td>
                      <td className="cell-num">{resource.scopeCount}</td>
                      <td className="cell-num">{resource.clientCount}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        {detail.data ? (
          <ResourceLeaf
            key={detail.data.summary.id}
            resource={detail.data}
            canWrite={canWrite}
            onEdit={() => setForm({ resource: detail.data })}
            onCreateScope={() => setScopeForm({ scope: null })}
            onEditScope={(scope) => setScopeForm({ scope })}
            onDeleteScope={setConfirmScope}
            onDelete={() => setConfirmDelete(detail.data)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{resources.isLoading ? t("common.loading") : t("resources.empty")}</h2>
          </aside>
        )}
      </div>

      {form ? (
        <ResourceFormDialog
          resource={form.resource}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            setSelectedId(saved.summary.id);
            refresh();
          }}
        />
      ) : null}

      {scopeForm && detail.data ? (
        <ScopeFormDialog
          resourceId={detail.data.summary.id}
          scope={scopeForm.scope ?? undefined}
          onClose={() => setScopeForm(null)}
          onSaved={() => {
            setScopeForm(null);
            refresh();
          }}
        />
      ) : null}

      {confirmDelete ? (
        <ConfirmDialog
          title={t("resources.deleteConfirm")}
          message={confirmDelete.summary.identifier}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirmDelete.summary.id)}
          onClose={() => setConfirmDelete(null)}
        />
      ) : null}

      {confirmScope ? (
        <ConfirmDialog
          title={t("resources.deleteScopeConfirm")}
          message={confirmScope.name}
          busy={removeScope.isPending}
          onConfirm={() => removeScope.mutate(confirmScope.id)}
          onClose={() => setConfirmScope(null)}
        />
      ) : null}
    </div>
  );
}
