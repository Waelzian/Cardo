import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ExternalLink, Plus } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router-dom";
import { certificateBindingsApi, errorMessage } from "@/panel/api";
import type { GatewayCertificateBinding } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import {
  bindingBadgeStatus,
  bindingStatusLabel,
  formatDate,
} from "@/panel/pages/certificates/certificateFormat";
import { BindingFormDialog } from "./BindingFormDialog";

const PAGE_SIZE = 25;

export function CertificateBindingsPage() {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [usage, setUsage] = useState("all");
  const [status, setStatus] = useState("all");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [detach, setDetach] = useState<GatewayCertificateBinding | null>(null);
  const canWrite = hasPermission(user, "gateway.write");
  const deployment = scope.deployments.find((item) => item.id === scope.depId);
  const pushEnabled = deployment?.certificatePushEnabled ?? true;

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
        <WorkspaceHeading title={t("certificates.detail.bindings")} />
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

  const columns: ResourceColumn<GatewayCertificateBinding>[] = [
    {
      key: "name",
      label: t("certificates.form.bindingName"),
      rowHeader: true,
      cell: (binding) => (
        <span>
          {binding.name}
          <small className="f-muted mono"> · {binding.certificateName}</small>
        </span>
      ),
    },
    {
      key: "usage",
      label: t("certificates.binding.usage"),
      cell: (binding) => <StatusBadge>{binding.usage}</StatusBadge>,
    },
    {
      key: "status",
      label: t("certificates.binding.status"),
      cell: (binding) => (
        <StatusBadge tone={bindingBadgeStatus(binding.status)}>
          {bindingStatusLabel(binding.status, t)}
        </StatusBadge>
      ),
    },
    {
      key: "version",
      label: t("certificates.binding.appliedVersion"),
      cell: (binding) => (
        <span className="mono">{binding.appliedMaterialVersion} / {binding.materialVersion}</span>
      ),
    },
    {
      key: "expires",
      label: t("certificates.table.expires"),
      cell: (binding) => formatDate(binding.certificateExpiresAt, lang),
    },
    {
      key: "error",
      label: t("certificates.binding.lastError"),
      cell: (binding) => binding.lastError ?? "—",
    },
    ...(canWrite
      ? [{
          key: "actions",
          label: "",
          cell: (binding: GatewayCertificateBinding) => (
            <Button size="small" variant="quiet" onClick={() => setDetach(binding)}>
              {t("certificates.detach")}
            </Button>
          ),
        } as ResourceColumn<GatewayCertificateBinding>]
      : []),
  ];

  return (
    <div className="workspace-page">
      <WorkspaceHeading
        title={t("certificates.detail.bindings")}
        description={t("certificates.subtitle")}
        actions={
          <div className="f-inline-actions">
            <Link className="f-button f-button--quiet f-button--small" to="/gateway/certificates">
              <ExternalLink size={16} aria-hidden="true" />
              {t("nav.certificateCenter")}
            </Link>
            {canWrite ? (
              <Button variant="primary" onClick={() => setCreating(true)}>
                <Plus size={17} aria-hidden="true" />
                {t("certificates.attach")}
              </Button>
            ) : null}
          </div>
        }
      />

      <dl className="f-summary">
        {summaryItems.map((item) => (
          <div key={item.label}>
            <dt>{item.label}</dt>
            <dd>{item.value}</dd>
          </div>
        ))}
      </dl>

      <div className="workspace-toolbar">
        <select
          className="f-control"
          value={usage}
          onChange={(event) => { setUsage(event.target.value); setPage(1); }}
        >
          <option value="all">{t("certificates.binding.usage")}</option>
          <option value="server">server</option>
          <option value="client">client</option>
        </select>
        <select
          className="f-control"
          value={status}
          onChange={(event) => { setStatus(event.target.value); setPage(1); }}
        >
          <option value="all">{t("certificates.binding.status")}</option>
          <option value="attention">{t("certificates.status.attention")}</option>
          <option value="applied">{t("certificates.binding.applied")}</option>
          <option value="pending">{t("certificates.binding.pending")}</option>
          <option value="failed">{t("certificates.binding.failed")}</option>
          <option value="blocked">{t("certificates.binding.blocked")}</option>
        </select>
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
            <Button size="small" variant="primary" onClick={() => setCreating(true)}>
              {t("certificates.attach")}
            </Button>
          ) : undefined}
        />
      ) : (
        <ResourceTable
          caption={t("certificates.detail.bindings")}
          rows={rows}
          columns={columns}
          rowKey={(binding) => binding.id}
        />
      )}

      <div className="f-pagination">
        <Button
          size="small"
          variant="quiet"
          disabled={page <= 1}
          onClick={() => setPage((value) => Math.max(1, value - 1))}
        >
          {t("common.previous")}
        </Button>
        <span>{page} / {Math.max(1, Math.ceil((list.data?.total ?? 0) / PAGE_SIZE))}</span>
        <Button
          size="small"
          variant="quiet"
          disabled={page * PAGE_SIZE >= (list.data?.total ?? 0)}
          onClick={() => setPage((value) => value + 1)}
        >
          {t("common.next")}
        </Button>
      </div>

      {creating ? (
        <BindingFormDialog
          deploymentId={scope.depId}
          certificatePushEnabled={pushEnabled}
          onClose={() => setCreating(false)}
          onSaved={() => {
            setCreating(false);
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
