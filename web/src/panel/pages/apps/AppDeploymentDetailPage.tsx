import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import { appsApi, deploymentsApi, errorMessage } from "@/panel/api";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { LoadError } from "@/shared/components/ui/LoadError";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { DeploymentActionDialog, type DeploymentAction } from "./DeploymentActionDialog";
import { DeploymentContainers } from "./DeploymentContainers";
import { DeploymentOperations } from "./DeploymentOperations";
import { DeploymentOverview } from "./DeploymentOverview";
import { DeploymentRevisions } from "./DeploymentRevisions";
import { DeploymentExposures } from "./DeploymentExposures";
import { DeploymentDetailHeader } from "./DeploymentDetailHeader";
import { ExposeGatewayDialog } from "./ExposeGatewayDialog";
import { SaveAsPackageDialog } from "./SaveAsPackageDialog";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

type Tab = "overview" | "revisions" | "operations" | "containers";

export function AppDeploymentDetailPage() {
  const { id } = useParams();
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<Tab>("overview");
  const [action, setAction] = useState<DeploymentAction | null>(null);
  const [exposeOpen, setExposeOpen] = useState(false);
  const [saveOpen, setSaveOpen] = useState(false);
  const [approval, setApproval] = useState<{ kind: "approve" | "reject" | "cancel"; operationId: string } | null>(null);

  const detail = useQuery({
    queryKey: ["app-deployment", id],
    queryFn: () => appsApi.deployments.get(id!),
    enabled: Boolean(id),
    refetchInterval: 10_000,
  });

  // 应用商店网关应用的自动注册实例；手工注册的网关不返回。
  const autoGateway = useQuery({
    queryKey: ["gateway-deployment-by-source-app", id],
    queryFn: () => deploymentsApi.bySourceApp(id!),
    enabled: Boolean(id) && hasPermission(user, "gateway.read"),
    staleTime: 15_000,
    refetchInterval: 30_000,
  });

  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ["app-deployment", id] });
    void queryClient.invalidateQueries({ queryKey: ["app-deployments"] });
  };

  const check = useMutation({
    mutationFn: () => appsApi.deployments.check(id!),
    onSuccess: (result) => {
      notify(result.ok ? "success" : "error", result.ok ? t("apps.deployments.detail.checkOk") : result.summary);
      refresh();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const simple = useMutation({
    mutationFn: (next: "start" | "stop") =>
      appsApi.deployments.requestOperation(id!, { action: next }),
    onSuccess: () => { notify("success", t("apps.operation.done")); refresh(); },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const decide = useMutation({
    mutationFn: () => approval?.kind === "approve"
      ? appsApi.operations.approve(approval.operationId)
      : approval?.kind === "cancel"
        ? appsApi.operations.cancel(approval.operationId)
        : appsApi.operations.reject(approval!.operationId),
    onSuccess: () => { notify("success", t("apps.operation.done")); setApproval(null); refresh(); },
    onError: (err) => notify("error", errorMessage(err)),
  });

  if (detail.isLoading) return <div className="workspace-page"><DetailSkeleton label={t("common.loading")} /></div>;

  // 加载失败时给出可重试的错误板，而不是留一片空白画布。
  if (!detail.data) {
    return (
      <div className="workspace-page apps-workspace">
        <Link className="apps-back" to="/nodes/deployments">
          <ArrowLeft size={16} aria-hidden="true" /> {t("apps.deployments.detail.back")}
        </Link>
        <LoadError
          title={t("apps.deployments.loadError")}
          message={errorMessage(detail.error)}
          onRetry={() => { void detail.refetch(); }}
        />
      </div>
    );
  }

  const { summary } = detail.data;
  const canDeploy = hasPermission(user, "apps.deploy");
  const canWrite = hasPermission(user, "apps.write");
  const canApprove = hasPermission(user, "apps.approve");
  const canGateway = hasPermission(user, "gateway.write");
  const hasApplied = summary.appliedRevisionNumber !== null;

  return (
    <div className="workspace-page apps-workspace">
      <DeploymentDetailHeader
        summary={summary}
        autoGateway={autoGateway.data}
        canDeploy={canDeploy}
        canWrite={canWrite}
        canGateway={canGateway}
        hasApplied={hasApplied}
        checkBusy={check.isPending}
        simpleBusy={simple.isPending}
        onCheck={() => check.mutate()}
        onExpose={() => setExposeOpen(true)}
        onSave={() => setSaveOpen(true)}
        onAction={setAction}
        onStart={() => simple.mutate("start")}
        onStop={() => simple.mutate("stop")}
      />

      <FocusTabs
        ariaLabel={t("apps.deployments.title")}
        value={tab}
        onChange={setTab}
        items={[
          { key: "overview", label: t("apps.deployments.detail.overview") },
          { key: "revisions", label: t("apps.deployments.detail.revisions"), count: detail.data.revisions.length },
          { key: "operations", label: t("apps.deployments.detail.operations"), count: detail.data.operations.length },
          { key: "containers", label: t("apps.deployments.detail.containers"), count: detail.data.lastCheck?.containers.length ?? 0 },
        ]}
      />

      <div className="apps-tab-panel" role="tabpanel">
        {tab === "overview" && (
          <div className="f-stack">
            <DeploymentOverview
              detail={detail.data}
              canExpose={canGateway}
              onExpose={() => setExposeOpen(true)}
            />
            <DeploymentExposures deploymentId={summary.id} canManage={canGateway} />
          </div>
        )}
        {tab === "revisions" && <DeploymentRevisions detail={detail.data} />}
        {tab === "operations" && (
          <DeploymentOperations
            detail={detail.data}
            canApprove={canApprove}
            canCancel={canDeploy}
            onApprove={(operationId) => setApproval({ kind: "approve", operationId })}
            onReject={(operationId) => setApproval({ kind: "reject", operationId })}
            onCancel={(operationId) => setApproval({ kind: "cancel", operationId })}
          />
        )}
        {tab === "containers" && <DeploymentContainers detail={detail.data} />}
      </div>

      {action && (
        <DeploymentActionDialog
          kind={action}
          detail={detail.data}
          onClose={() => setAction(null)}
          onDone={refresh}
        />
      )}

      {approval && (
        <ConfirmDialog
          title={t(`apps.operation.${approval.kind}`)}
          message={t(
            approval.kind === "approve"
              ? "apps.operation.confirmApprove"
              : approval.kind === "cancel"
                ? "apps.operation.confirmCancel"
                : "apps.operation.confirmReject",
          )}
          confirmLabel={t(`apps.operation.${approval.kind}`)}
          busy={decide.isPending}
          onConfirm={() => decide.mutate()}
          onClose={() => setApproval(null)}
        />
      )}

      {saveOpen ? (
        <SaveAsPackageDialog
          deploymentId={summary.id}
          defaultName={summary.name}
          onClose={() => setSaveOpen(false)}
        />
      ) : null}

      {exposeOpen ? (
        <ExposeGatewayDialog
          source={{
            sourceType: "deployment",
            sourceId: summary.id,
            applicationName: summary.name,
            serverId: summary.nodeId,
            ports: summary.ports.map((port) => ({
              hostPort: port.hostPort,
              containerPort: port.containerPort,
              protocol: port.protocol,
              label: `${port.containerName}/${port.portName}`,
            })),
          }}
          onClose={() => setExposeOpen(false)}
        />
      ) : null}
    </div>
  );
}
