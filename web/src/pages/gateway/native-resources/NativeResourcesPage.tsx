import { errorMessage, nativeResourcesApi } from "@/api";
import type { NativeResource } from "@/api/types";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router-dom";
import { PageHeader } from "@/components/layout/PageHeader";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { NativeResourceDialog } from "./NativeResourceDialog";
import { NativeResourceImportDialog } from "./NativeResourceImportDialog";
import { NativeResourceLeaf } from "./NativeResourceLeaf";
import { nativeKey, NativeResourcesTable } from "./NativeResourcesTable";

export function NativeResourcesPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [selectedKey, setSelectedKey] = useState<string | null>(null);
  const [editor, setEditor] = useState<{ resource: NativeResource | null } | null>(null);
  const [importing, setImporting] = useState(false);
  const [deleting, setDeleting] = useState<NativeResource | null>(null);
  const [outcome, setOutcome] = useState<{ warnings: string[]; schemaValidated: boolean } | null>(null);
  const canWrite = hasPermission(user, "gateway.write");

  const list = useQuery({
    queryKey: ["gateway-native-resources", scope.depId],
    queryFn: () => nativeResourcesApi.list(scope.depId!),
    enabled: Boolean(scope.depId),
  });

  const deploymentName = scope.deployments.find((item) => item.id === scope.depId)?.name ?? "—";
  const enabled = list.data?.enabled === true;
  const items = list.data?.items ?? [];
  const selected = items.find((item) => nativeKey(item) === selectedKey) ?? null;

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-native-resources", scope.depId] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  };

  const remove = useMutation({
    mutationFn: (resource: NativeResource) =>
      nativeResourcesApi.remove(scope.depId!, resource.kind, resource.resourceId),
    onSuccess: () => {
      setDeleting(null);
      setSelectedKey(null);
      notify("success", t("gateway.nativeResources.deleted"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.nativeResources.title")}
        subtitle={t("gateway.nativeResources.subtitle")}
        actions={
          enabled && canWrite && scope.depId ? (
            <>
              <button
                type="button"
                className="btn btn-ghost"
                onClick={() => setImporting(true)}
              >
                {t("gateway.nativeResources.import")}
              </button>
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => setEditor({ resource: null })}
              >
                {t("gateway.nativeResources.newResource")}
              </button>
            </>
          ) : null
        }
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.nativeResources.title")}>
          {!scope.depId ? (
            <GatewayScopeEmpty />
          ) : (
            <>
              <div className="table-toolbar">
                <span className="cell-strong">{deploymentName}</span>
                {enabled ? (
                  <span className="tag">{t("gateway.security.nativeEnabledTag")}</span>
                ) : (
                  <span className="tag tag--dim">{t("gateway.nativeResources.disabledTitle")}</span>
                )}
                <span className="toolbar-count tnum">
                  {items.length} · {list.data?.patchCount ?? 0}
                </span>
              </div>

              {list.isError ? (
                <p className="hint">{errorMessage(list.error)}</p>
              ) : list.isLoading ? (
                <div className="loading-block">
                  <span className="spinner" aria-hidden="true" />
                  {t("common.loading")}
                </div>
              ) : !enabled ? (
                <div className="table-empty">
                  <h2>{t("gateway.nativeResources.disabledTitle")}</h2>
                  <p>{t("gateway.nativeResources.disabledHint")}</p>
                  <Link className="btn btn-small" to="/gateway/environments">
                    {t("gateway.nativeResources.goToInstances")}
                  </Link>
                </div>
              ) : (
                <NativeResourcesTable
                  rows={items}
                  selectedKey={selectedKey}
                  onSelect={(resource) => setSelectedKey(nativeKey(resource))}
                />
              )}

              {outcome ? (
                <div className="notice" role="status">
                  <span className="hint">
                    {outcome.schemaValidated
                      ? t("gateway.nativeResources.dialog.schemaValidated")
                      : t("gateway.nativeResources.dialog.schemaSkipped")}
                  </span>
                  {outcome.warnings.length > 0 ? (
                    <ul>
                      {outcome.warnings.map((item) => (
                        <li key={item}>{item}</li>
                      ))}
                    </ul>
                  ) : null}
                </div>
              ) : null}

              <footer className="list-foot">
                <span>{t("gateway.nativeResources.subtitle")}</span>
                <span className="tnum">{items.filter((item) => item.enabled).length}</span>
              </footer>
            </>
          )}
        </section>

        {selected ? (
          <NativeResourceLeaf
            resource={selected}
            canWrite={canWrite && enabled}
            onEdit={() => setEditor({ resource: selected })}
            onDelete={() => setDeleting(selected)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("gateway.nativeResources.leafRecord")}</h2>
            <p>
              {enabled
                ? t("gateway.nativeResources.emptyHint")
                : t("gateway.nativeResources.disabledHint")}
            </p>
          </aside>
        )}
      </div>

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
        <Modal
          title={t("gateway.nativeResources.deleteTitle")}
          onClose={() => setDeleting(null)}
          footer={
            <>
              <button type="button" className="btn" onClick={() => setDeleting(null)}>
                {t("common.cancel")}
              </button>
              <button
                type="button"
                className="btn btn-primary"
                disabled={remove.isPending}
                onClick={() => remove.mutate(deleting)}
              >
                {remove.isPending
                  ? t("common.saving")
                  : t("gateway.nativeResources.deleteAction")}
              </button>
            </>
          }
        >
          <p className="hint">
            {t("gateway.nativeResources.deleteConfirm", {
              kind: deleting.kind,
              id: deleting.resourceId,
            })}
          </p>
        </Modal>
      ) : null}
    </div>
  );
}
