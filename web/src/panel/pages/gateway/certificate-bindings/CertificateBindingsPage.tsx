import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ExternalLink, Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { certificateBindingsApi, errorMessage } from "@/panel/api";
import type { GatewayCertificateBinding } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Select } from "@/shared/components/ui/FormControls";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { BindingFormDialog } from "./BindingFormDialog";
import { CertificateBindingsTable } from "./CertificateBindingsTable";
import "../../identity/shared/IdentityWorkspace.css";

const PAGE_SIZE = 25;

export function CertificateBindingsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [usage, setUsage] = useState("all");
  const [status, setStatus] = useState("all");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<GatewayCertificateBinding | null>(null);
  const [detach, setDetach] = useState<GatewayCertificateBinding | null>(null);
  const canWrite = hasPermission(user, "certificates.write") && hasPermission(user, "gateway.write");
  const deployment = scope.deployments.find((item) => item.id === scope.depId);
  const pushEnabled = deployment?.certificatePushEnabled ?? false;

  useEffect(() => {
    setUsage("all");
    setStatus("all");
    setPage(1);
    setCreating(false);
    setEditing(null);
    setDetach(null);
  }, [scope.depId]);

  const summary = useQuery({
    queryKey: ["certificate-bindings-summary", scope.depId],
    queryFn: () => certificateBindingsApi.summary(scope.depId!),
    enabled: Boolean(scope.depId),
    refetchInterval: 30_000,
  });

  const list = useQuery({
    queryKey: ["certificate-bindings", scope.depId, usage, status, page],
    queryFn: () => certificateBindingsApi.list(scope.depId!, {
      usage: usage === "all" ? undefined : usage,
      status: status === "all" ? undefined : status,
      page,
      pageSize: PAGE_SIZE,
    }),
    enabled: Boolean(scope.depId),
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["certificate-bindings"] });
    queryClient.invalidateQueries({ queryKey: ["certificate-bindings-summary"] });
    queryClient.invalidateQueries({ queryKey: ["certificate"] });
    queryClient.invalidateQueries({ queryKey: ["certificates"] });
    queryClient.invalidateQueries({ queryKey: ["certificates-summary"] });
  };

  const remove = useMutation({
    mutationFn: (id: string) => certificateBindingsApi.remove(id),
    onSuccess: () => {
      notify("success", t("certificates.detachSaved"));
      setDetach(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  if (!scope.depId) {
    return (
      <div className="workspace-page">
        <WorkspaceHeading title={t("certificates.bindings.title")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }

  const rows = list.data?.items ?? [];
  const summaryItems = [
    { label: t("certificates.summary.bindings"), value: summary.data?.total ?? list.data?.total ?? "—" },
    { label: t("certificates.binding.applied"), value: summary.data?.applied ?? "—" },
    { label: t("certificates.binding.failed"), value: summary.data?.failed ?? "—" },
    { label: t("certificates.binding.blocked"), value: summary.data?.blocked ?? "—" },
  ];

  return (
    <div className="workspace-page">
      <WorkspaceHeading
        title={t("certificates.bindings.title")}
        description={t("certificates.bindings.subtitle")}
        actions={
          <>
            <Link className="f-button f-button--quiet f-button--small" to="/certificates">
              <ExternalLink size={16} aria-hidden="true" />
              {t("nav.certificateCenter")}
            </Link>
            {canWrite ? (
              <Button variant="primary" onClick={() => setCreating(true)}>
                <Plus size={17} aria-hidden="true" />
                {t("certificates.attach")}
              </Button>
            ) : null}
          </>
        }
      />

      <Summary items={summaryItems} name="certificate-bindings" />

      <div className="workspace-toolbar">
        <Select
          aria-label={t("certificates.binding.usage")}
          value={usage}
          onChange={(event) => { setUsage(event.target.value); setPage(1); }}
        >
          <option value="all">{t("certificates.binding.usage")}</option>
          <option value="server">server</option>
          <option value="client">client</option>
        </Select>
        <Select
          aria-label={t("certificates.binding.status")}
          value={status}
          onChange={(event) => { setStatus(event.target.value); setPage(1); }}
        >
          <option value="all">{t("certificates.binding.status")}</option>
          <option value="attention">{t("certificates.status.attention")}</option>
          <option value="applied">{t("certificates.binding.applied")}</option>
          <option value="pending">{t("certificates.binding.pending")}</option>
          <option value="syncing">{t("certificates.binding.syncing")}</option>
          <option value="failed">{t("certificates.binding.failed")}</option>
          <option value="blocked">{t("certificates.binding.blocked")}</option>
        </Select>
        <Button
          size="small"
          variant="quiet"
          busy={list.isFetching || summary.isFetching}
          onClick={() => { void list.refetch(); void summary.refetch(); }}
        >
          {t("certificates.refresh")}
        </Button>
      </div>

      {list.isError ? (
        <div className="f-load-error" role="alert">
          <h2>{t("certificates.loadError")}</h2>
          <p>{errorMessage(list.error)}</p>
          <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : list.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={6} rows={5} />
      ) : rows.length === 0 ? (
        <EmptyState
          title={t("certificates.detail.noBindings")}
          action={canWrite ? (
            <Button size="small" variant="secondary" onClick={() => setCreating(true)}>
              {t("certificates.attach")}
            </Button>
          ) : undefined}
        />
      ) : (
        <CertificateBindingsTable
          rows={rows}
          canWrite={canWrite}
          onEdit={setEditing}
          onDetach={setDetach}
        />
      )}

      <div className="workspace-list-foot">
        <Pagination page={page} pageSize={PAGE_SIZE} total={list.data?.total ?? 0} onPage={setPage} />
      </div>

      {creating || editing ? (
        <BindingFormDialog
          deploymentId={scope.depId}
          certificatePushEnabled={pushEnabled}
          binding={editing}
          onClose={() => { setCreating(false); setEditing(null); }}
          onSaved={() => {
            setCreating(false);
            setEditing(null);
            invalidate();
          }}
        />
      ) : null}

      {detach ? (
        <ConfirmDialog
          title={t("certificates.detach")}
          message={t("certificates.detachConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(detach.id)}
          onClose={() => setDetach(null)}
        />
      ) : null}
    </div>
  );
}
