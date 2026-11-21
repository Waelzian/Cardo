import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, resourcesApi, scopesApi } from "@/api";
import type { ScopeInfo } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { hasPermission } from "@/lib/permissions";
import { ScopeFormDialog } from "../resources/ScopeFormDialog";

export function ScopesPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "resources.write");

  const [search, setSearch] = useState("");
  const [editing, setEditing] = useState<ScopeInfo | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<ScopeInfo | null>(null);

  const scopes = useQuery({ queryKey: ["scopes"], queryFn: scopesApi.list, staleTime: 30_000 });
  const resources = useQuery({
    queryKey: ["resources"],
    queryFn: resourcesApi.list,
    staleTime: 60_000,
  });

  const rows = (scopes.data ?? []).filter((scope) => {
    const needle = search.trim().toLowerCase();
    return !needle
      || scope.name.toLowerCase().includes(needle)
      || scope.displayName.toLowerCase().includes(needle);
  });

  const resourceName = (scope: ScopeInfo) =>
    scope.resourceId
      ? (resources.data ?? []).find((resource) => resource.id === scope.resourceId)?.displayName
        ?? scope.resourceId.slice(0, 8)
      : t("scopes.platform");

  const remove = useMutation({
    mutationFn: (id: string) => scopesApi.remove(id),
    onSuccess: () => {
      notify("success", t("scopes.deleted"));
      queryClient.invalidateQueries({ queryKey: ["scopes"] });
      queryClient.invalidateQueries({ queryKey: ["resources"] });
      setConfirmDelete(null);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const all = scopes.data ?? [];
  const platform = all.filter((scope) => !scope.resourceId).length;
  const builtin = all.filter((scope) => scope.isBuiltin).length;

  return (
    <div className="page">
      <PageHeader title={t("scopes.title")} subtitle={t("scopes.subtitle")} />

      <SummaryStrip
        items={[
          { label: t("scopes.summary.total"), value: all.length },
          { label: t("scopes.summary.platform"), value: platform },
          { label: t("scopes.summary.resource"), value: all.length - platform },
          { label: t("scopes.summary.builtin"), value: builtin },
        ]}
      />

      <div className="page-body page-body--wide">
        <section className="list-card" aria-label={t("scopes.title")}>
          <div className="table-toolbar">
            <label className="field field-search">
              <span className="sr-only">{t("scopes.searchPlaceholder")}</span>
              <input
                id="page-search"
                type="search"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                placeholder={t("scopes.searchPlaceholder")}
              />
            </label>
            <span className="toolbar-count tnum">
              {rows.length} {t("common.rows")}
            </span>
          </div>

          {rows.length === 0 ? (
            <div className="table-empty">
              <h2>{t("scopes.empty")}</h2>
            </div>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>{t("resources.scopeName")}</th>
                    <th>{t("resources.scopeDisplayName")}</th>
                    <th>{t("scopes.resource")}</th>
                    <th>{t("scopes.clientCount")}</th>
                    <th>{t("common.created")}</th>
                    {canWrite ? <th /> : null}
                  </tr>
                </thead>
                <tbody>
                  {rows.map((scope) => (
                    <tr key={scope.id}>
                      <td>
                        <span className="cell-strong">{scope.name}</span>
                        {scope.isBuiltin ? (
                          <span className="tag" style={{ marginLeft: 7 }}>
                            {t("scopes.builtin")}
                          </span>
                        ) : null}
                      </td>
                      <td>{scope.displayName}</td>
                      <td>{resourceName(scope)}</td>
                      <td className="cell-num">{scope.clientCount}</td>
                      <td className="cell-num">{formatDateTime(scope.createdAt, lang)}</td>
                      {canWrite ? (
                        <td className="cell-action">
                          <div className="row" style={{ flexWrap: "nowrap", justifyContent: "flex-end" }}>
                            <button
                              type="button"
                              className="btn btn-small btn-quiet"
                              onClick={() => setEditing(scope)}
                            >
                              {t("common.edit")}
                            </button>
                            {!scope.isBuiltin ? (
                              <button
                                type="button"
                                className="btn btn-small btn-quiet"
                                onClick={() => setConfirmDelete(scope)}
                              >
                                {t("common.delete")}
                              </button>
                            ) : null}
                          </div>
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      </div>

      {editing ? (
        <ScopeFormDialog
          scope={editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            queryClient.invalidateQueries({ queryKey: ["scopes"] });
            queryClient.invalidateQueries({ queryKey: ["resources"] });
          }}
        />
      ) : null}

      {confirmDelete ? (
        <ConfirmDialog
          title={t("scopes.deleteConfirm")}
          message={confirmDelete.name}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirmDelete.id)}
          onClose={() => setConfirmDelete(null)}
        />
      ) : null}
    </div>
  );
}
