import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { RegistryDetailView } from "./RegistryDetailView";
import { RegistryFormDialog } from "./RegistryFormDialog";
import { RegistryListView } from "./RegistryListView";
import { CredentialsDialog } from "./CredentialsDialog";
import { DeploymentFormDialog } from "./DeploymentFormDialog";
import { DeploymentGrantsDialog } from "./DeploymentGrantsDialog";
import { DeploymentWizardDialog } from "./DeploymentWizardDialog";
import { PAGE_SIZE, useRegistryPage } from "./useRegistryPage";
import "../../identity/shared/IdentityWorkspace.css";
import "./RegistryPage.css";

export function RegistryPage() {
  const {
    t,
    pane,
    search,
    setSearch,
    kind,
    setKind,
    health,
    setHealth,
    page,
    setPage,
    view,
    formOpen,
    setFormOpen,
    createOpen,
    setCreateOpen,
    editId,
    setEditId,
    credentialsId,
    setCredentialsId,
    grantsTarget,
    setGrantsTarget,
    offlineTarget,
    setOfflineTarget,
    checkResult,
    canWrite,
    canPublish,
    canManageGrants,
    summary,
    list,
    detail,
    editDetail,
    offline,
    probe,
    check,
    move,
    changeFilter,
    rows,
    selected,
    waitingForDep,
    invalidate,
    refetchDetail,
  } = useRegistryPage();

  return (
    <div className="workspace-page" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("gateway.registry.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={refetchDetail}>{t("common.retry")}</Button>
          </div>
        ) : selected ? (
          <RegistryDetailView
            key={selected.id}
            entry={selected}
            canWrite={canWrite}
            probing={probe.isPending && probe.variables === selected.id}
            checking={check.isPending && check.variables === selected.id}
            checkResult={checkResult}
            onBack={() => move({ kind: "list" })}
            onProbe={() => probe.mutate(selected.id)}
            onCheckDrift={() => check.mutate(selected.id)}
            onEdit={() => setEditId(selected.id)}
            onEditRegistration={() => setFormOpen(true)}
            onCredentials={() => setCredentialsId(selected.id)}
            onGrants={() => setGrantsTarget({ id: selected.id, name: selected.name })}
            onOffline={() => setOfflineTarget(selected)}
            canPublish={canPublish}
            canManageGrants={canManageGrants}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : waitingForDep ? (
        <DetailSkeleton label={t("common.loading")} />
      ) : (
        <RegistryListView
          summary={summary.data ?? { total: 0, managed: 0, external: 0, healthy: 0, attention: 0 }}
          rows={rows}
          total={list.data?.total ?? 0}
          loading={list.isLoading}
          error={list.isError}
          refreshing={list.isFetching || summary.isFetching}
          search={search}
          kind={kind}
          health={health}
          page={page}
          pageSize={PAGE_SIZE}
          onSearch={(value) => changeFilter(setSearch, value)}
          onKind={(value) => changeFilter(setKind, value)}
          onHealth={(value) => changeFilter(setHealth, value)}
          onRefresh={() => { void list.refetch(); void summary.refetch(); }}
          onRetry={() => { void list.refetch(); }}
          onSelect={(id) => move({ kind: "detail", id })}
          onPage={setPage}
          canWrite={canWrite}
          onCreate={() => setCreateOpen(true)}
        />
      )}

      {formOpen && selected ? (
        <RegistryFormDialog
          entry={selected}
          onClose={() => setFormOpen(false)}
          onSaved={() => {
            setFormOpen(false);
            invalidate();
            refetchDetail();
          }}
        />
      ) : null}

      {createOpen ? (
        <DeploymentWizardDialog
          onClose={() => setCreateOpen(false)}
          onSaved={() => {
            setCreateOpen(false);
            invalidate();
          }}
        />
      ) : null}

      {editId && editDetail.data ? (
        <DeploymentFormDialog
          key={editDetail.data.summary.id}
          deployment={editDetail.data.summary}
          onClose={() => setEditId(null)}
          onSaved={() => {
            setEditId(null);
            invalidate();
            refetchDetail();
          }}
        />
      ) : null}

      {credentialsId ? (
        <CredentialsDialog
          deploymentId={credentialsId}
          onClose={() => setCredentialsId(null)}
          onSaved={() => {
            setCredentialsId(null);
            invalidate();
          }}
        />
      ) : null}

      {grantsTarget ? (
        <DeploymentGrantsDialog
          deploymentId={grantsTarget.id}
          deploymentName={grantsTarget.name}
          onClose={() => setGrantsTarget(null)}
        />
      ) : null}

      {offlineTarget ? (
        <ConfirmDialog
          title={t(offlineTarget.kind === "external"
            ? "gateway.environments.deregister"
            : "gateway.environments.offline")}
          message={t(offlineTarget.kind === "external"
            ? "gateway.environments.deregisterConfirm"
            : "gateway.environments.offlineConfirm")}
          confirmLabel={t(offlineTarget.kind === "external"
            ? "gateway.environments.deregister"
            : "gateway.environments.offline")}
          busy={offline.isPending}
          onConfirm={() => offline.mutate(offlineTarget.id)}
          onClose={() => setOfflineTarget(null)}
        />
      ) : null}

    </div>
  );
}
