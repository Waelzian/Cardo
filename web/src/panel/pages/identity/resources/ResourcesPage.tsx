import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useLayoutEffect, useRef, useState } from "react";
import { errorMessage, resourcesApi, scopesApi } from "@/panel/api";
import type { ResourceDetail, ScopeInfo } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { ResourceDetailView } from "./ResourceDetailView";
import { ResourceFormDialog } from "./ResourceFormDialog";
import { ResourcesTable } from "./ResourcesTable";
import { ScopeFormDialog } from "./ScopeFormDialog";
import "../shared/IdentityWorkspace.css";

type View = { kind: "list" } | { kind: "detail"; id: string };

export function ResourcesPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "resources.write");

  const [search, setSearch] = useState("");
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ resource: ResourceDetail | null } | null>(null);
  const [scopeForm, setScopeForm] = useState<{ scope: ScopeInfo | null } | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<ResourceDetail | null>(null);
  const [confirmScope, setConfirmScope] = useState<ScopeInfo | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);

  const resources = useQuery({ queryKey: ["resources"], queryFn: resourcesApi.list, staleTime: 30_000 });
  const rows = (resources.data ?? []).filter((resource) => {
    const needle = search.trim().toLowerCase();
    return !needle
      || resource.identifier.toLowerCase().includes(needle)
      || resource.displayName.toLowerCase().includes(needle);
  });
  const detailId = view.kind === "detail" ? view.id : null;
  const detail = useQuery({
    queryKey: ["resource", detailId],
    queryFn: () => resourcesApi.get(detailId!),
    enabled: Boolean(detailId),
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
      if (view.kind === "detail") move({ kind: "list" });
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

  const all = resources.data ?? [];
  const enabled = all.filter((resource) => resource.enabled).length;
  const scopeTotal = all.reduce((sum, resource) => sum + resource.scopeCount, 0);
  const clientTotal = all.reduce((sum, resource) => sum + resource.clientCount, 0);
  const summary = [
    { label: t("resources.summary.total"), value: all.length },
    { label: t("resources.summary.enabled"), value: enabled },
    { label: t("resources.summary.scopes"), value: scopeTotal },
    { label: t("resources.summary.clients"), value: clientTotal },
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("resources.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : detail.data ? (
          <ResourceDetailView
            key={detail.data.summary.id}
            resource={detail.data}
            canWrite={canWrite}
            onBack={() => move({ kind: "list" })}
            onEdit={() => setForm({ resource: detail.data })}
            onCreateScope={() => setScopeForm({ scope: null })}
            onEditScope={(scope) => setScopeForm({ scope })}
            onDeleteScope={setConfirmScope}
            onDelete={() => setConfirmDelete(detail.data)}
          />
        ) : (
          <DetailSkeleton label={t("common.loading")} />
        )
      ) : (
        <>
          <WorkspaceHeading
            title={t("resources.title")}
            description={t("resources.subtitle")}
            actions={canWrite && (
              <Button variant="primary" onClick={() => setForm({ resource: null })}>
                <Plus size={17} aria-hidden="true" />{t("resources.create")}
              </Button>
            )}
          />
          <dl className="f-summary">
            {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
          </dl>
          <div className="identity-toolbar">
            <Input
              type="search"
              value={search}
              placeholder={t("resources.searchPlaceholder")}
              aria-label={t("resources.searchPlaceholder")}
              onChange={(event) => setSearch(event.target.value)}
            />
            <span className="identity-toolbar-count">{rows.length} {t("common.rows")}</span>
          </div>
          <ResourcesTable
            rows={rows}
            loading={resources.isLoading}
            error={resources.isError && !resources.data}
            onRetry={() => { void resources.refetch(); }}
            onSelect={(id) => move({ kind: "detail", id })}
            onCreate={canWrite ? () => setForm({ resource: null }) : undefined}
          />
        </>
      )}

      {form ? (
        <ResourceFormDialog
          resource={form.resource}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            refresh();
            move({ kind: "detail", id: saved.summary.id });
          }}
        />
      ) : null}

      {scopeForm && detailId ? (
        <ScopeFormDialog
          resourceId={detailId}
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
