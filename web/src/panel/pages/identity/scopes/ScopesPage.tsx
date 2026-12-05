import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { errorMessage, resourcesApi, scopesApi } from "@/panel/api";
import type { ScopeInfo } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { ScopeFormDialog } from "../resources/ScopeFormDialog";
import "../shared/IdentityWorkspace.css";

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
  const resources = useQuery({ queryKey: ["resources"], queryFn: resourcesApi.list, staleTime: 60_000 });

  const rows = (scopes.data ?? []).filter((scope) => {
    const needle = search.trim().toLowerCase();
    return !needle
      || scope.name.toLowerCase().includes(needle)
      || scope.displayName.toLowerCase().includes(needle);
  });

  const resourceName = useMemo(() => {
    const names = new Map((resources.data ?? []).map((resource) => [resource.id, resource.displayName]));
    return (scope: ScopeInfo) =>
      scope.resourceId ? names.get(scope.resourceId) ?? scope.resourceId.slice(0, 8) : t("scopes.platform");
  }, [resources.data, t]);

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
  const summary = [
    { label: t("scopes.summary.total"), value: all.length },
    { label: t("scopes.summary.platform"), value: platform },
    { label: t("scopes.summary.resource"), value: all.length - platform },
    { label: t("scopes.summary.builtin"), value: builtin },
  ];

  const columns: ResourceColumn<ScopeInfo>[] = [
    {
      key: "name",
      label: t("resources.scopeName"),
      rowHeader: true,
      cell: (scope) => (
        <div className="workspace-record">
          <b>{scope.name}</b>
          {scope.isBuiltin ? <StatusBadge>{t("scopes.builtin")}</StatusBadge> : null}
        </div>
      ),
    },
    { key: "displayName", label: t("resources.scopeDisplayName"), cell: (scope) => scope.displayName },
    { key: "resource", label: t("scopes.resource"), cell: (scope) => resourceName(scope) },
    { key: "clients", label: t("scopes.clientCount"), cell: (scope) => scope.clientCount },
    { key: "created", label: t("common.created"), cell: (scope) => formatDateTime(scope.createdAt, lang) },
    ...(canWrite ? [{
      key: "actions",
      label: "",
      cell: (scope: ScopeInfo) => (
        <span className="workspace-inline-actions">
          <Button size="small" variant="quiet" onClick={() => setEditing(scope)}>{t("common.edit")}</Button>
          {!scope.isBuiltin ? (
            <Button size="small" variant="danger" onClick={() => setConfirmDelete(scope)}>{t("common.delete")}</Button>
          ) : null}
        </span>
      ),
    }] : []),
  ];

  return (
    <div className="workspace-page">
      <WorkspaceHeading title={t("scopes.title")} description={t("scopes.subtitle")} />
      <dl className="f-summary">
        {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
      </dl>
      <div className="workspace-toolbar">
        <Input
          type="search"
          value={search}
          placeholder={t("scopes.searchPlaceholder")}
          aria-label={t("scopes.searchPlaceholder")}
          onChange={(event) => setSearch(event.target.value)}
        />
        <span className="workspace-toolbar-count">{rows.length} {t("common.rows")}</span>
      </div>

      {scopes.isError && !scopes.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("scopes.loadError")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={() => { void scopes.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : scopes.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={4} rows={5} />
      ) : rows.length === 0 ? (
        <EmptyState title={t("scopes.empty")} />
      ) : (
        <ResourceTable caption={t("scopes.title")} rows={rows} columns={columns} rowKey={(scope) => scope.id} />
      )}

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
