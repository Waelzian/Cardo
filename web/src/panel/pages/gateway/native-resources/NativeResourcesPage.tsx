import { errorMessage, nativeResourcesApi } from "@/panel/api";
import type { NativeResource } from "@/shared/api/types";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLayoutEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { NativeResourceDetailView } from "./NativeResourceDetailView";
import { NativeResourceDialog } from "./NativeResourceDialog";
import { NativeResourceImportDialog } from "./NativeResourceImportDialog";
import { nativeKey, NativeResourcesTable } from "./NativeResourcesTable";
import "../../identity/shared/IdentityWorkspace.css";

type View = { kind: "list" } | { kind: "detail"; key: string };

export function NativeResourcesPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [view, setView] = useState<View>({ kind: "list" });
  const [editor, setEditor] = useState<{ resource: NativeResource | null } | null>(null);
  const [importing, setImporting] = useState(false);
  const [deleting, setDeleting] = useState<NativeResource | null>(null);
  const [outcome, setOutcome] = useState<{ warnings: string[]; schemaValidated: boolean } | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const canWrite = hasPermission(user, "gateway.write");

  const list = useQuery({
    queryKey: ["gateway-native-resources", scope.depId],
    queryFn: () => nativeResourcesApi.list(scope.depId!),
    enabled: Boolean(scope.depId),
  });

  const deploymentName = scope.deployments.find((item) => item.id === scope.depId)?.name ?? "—";
  const enabled = list.data?.enabled === true;
  const items = list.data?.items ?? [];
  const selected = view.kind === "detail"
    ? items.find((item) => nativeKey(item) === view.key) ?? null
    : null;

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-native-resources", scope.depId] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  };

  const remove = useMutation({
    mutationFn: (resource: NativeResource) =>
      nativeResourcesApi.remove(scope.depId!, resource.kind, resource.resourceId),
    onSuccess: () => {
      setDeleting(null);
      notify("success", t("gateway.nativeResources.deleted"));
      move({ kind: "list" });
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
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

  if (!scope.depId) {
    return (
      <div className="workspace-page">
        <WorkspaceHeading title={t("gateway.nativeResources.title")} description={t("gateway.nativeResources.subtitle")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }

  return (
    <div className="workspace-page" ref={pane} tabIndex={-1}>
      {view.kind === "detail" && selected ? (
        <NativeResourceDetailView
          key={nativeKey(selected)}
          resource={selected}
          canWrite={canWrite && enabled}
          onBack={() => move({ kind: "list" })}
          onEdit={() => setEditor({ resource: selected })}
          onDelete={() => setDeleting(selected)}
        />
      ) : (
        <>
          <WorkspaceHeading
            title={t("gateway.nativeResources.title")}
            description={t("gateway.nativeResources.subtitle")}
            actions={enabled && canWrite && (
              <>
                <Button variant="quiet" onClick={() => setImporting(true)}>
                  {t("gateway.nativeResources.import")}
                </Button>
                <Button variant="primary" onClick={() => setEditor({ resource: null })}>
                  {t("gateway.nativeResources.newResource")}
                </Button>
              </>
            )}
          />

          <div className="workspace-toolbar">
            <span className="mono">{deploymentName}</span>
            {enabled ? (
              <StatusBadge tone="success">{t("gateway.security.nativeEnabledTag")}</StatusBadge>
            ) : (
              <StatusBadge>{t("gateway.nativeResources.disabledTitle")}</StatusBadge>
            )}
            <span className="workspace-toolbar-count">{items.length} · {list.data?.patchCount ?? 0}</span>
          </div>

          {list.isError && !list.data ? (
            <div className="f-load-error" role="alert">
              <h2>{t("gateway.nativeResources.loadError")}</h2>
              <p>{errorMessage(list.error)}</p>
              <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
            </div>
          ) : list.isLoading ? (
            <TableSkeleton label={t("common.loading")} columns={6} rows={5} />
          ) : !enabled ? (
            <EmptyState
              title={t("gateway.nativeResources.disabledTitle")}
              description={t("gateway.nativeResources.disabledHint")}
              action={<Link className="f-button f-button--small f-button--secondary" to="/gateway/registry">
                {t("gateway.nativeResources.goToInstances")}
              </Link>}
            />
          ) : (
            <NativeResourcesTable rows={items} onSelect={(resource) => move({ kind: "detail", key: nativeKey(resource) })} />
          )}

          {outcome ? (
            <div className="f-notice" role="status">
              <span className="f-field__hint">
                {outcome.schemaValidated
                  ? t("gateway.nativeResources.dialog.schemaValidated")
                  : t("gateway.nativeResources.dialog.schemaSkipped")}
              </span>
              {outcome.warnings.length > 0 ? (
                <ul>{outcome.warnings.map((item) => <li key={item}>{item}</li>)}</ul>
              ) : null}
            </div>
          ) : null}

          <p className="f-field__hint">
            {t("gateway.nativeResources.enabledCount", { count: items.filter((item) => item.enabled).length })}
          </p>
        </>
      )}

      {editor && scope.depId ? (
        <NativeResourceDialog
          key={editor.resource ? nativeKey(editor.resource) : "create"}
          deploymentId={scope.depId}
          initial={editor.resource}
          onClose={() => setEditor(null)}
          onSaved={(warnings, schemaValidated) => setOutcome({ warnings, schemaValidated })}
        />
      ) : null}

      {importing && scope.depId ? (
        <NativeResourceImportDialog
          deploymentId={scope.depId}
          onClose={() => setImporting(false)}
          onSaved={(warnings, schemaValidated) => setOutcome({ warnings, schemaValidated })}
        />
      ) : null}

      {deleting ? (
        <ConfirmDialog
          title={t("gateway.nativeResources.deleteTitle")}
          message={t("gateway.nativeResources.deleteConfirm", { kind: deleting.kind, id: deleting.resourceId })}
          confirmLabel={t("gateway.nativeResources.deleteAction")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(deleting)}
          onClose={() => setDeleting(null)}
        />
      ) : null}
    </div>
  );
}
