import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Network } from "lucide-react";
import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import { appsApi, deploymentsApi, errorMessage } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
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
import { ExposeGatewayDialog } from "./ExposeGatewayDialog";
import { SaveAsPackageDialog } from "./SaveAsPackageDialog";
import { useAppLabels } from "./appsFormat";
import { GatewayStatusBadge } from "../gateway/shared/GatewayBadges";
import { useGatewayLabels } from "../gateway/shared/gatewayFormat";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

type Tab = "overview" | "revisions" | "operations" | "containers";

export function AppDeploymentDetailPage() {
  const { id } = useParams();
  const { t } = useI18n();
  const labels = useAppLabels();
  const gatewayLabels = useGatewayLabels();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<Tab>("overview");
  const [action, setAction] = useState<DeploymentAction | null>(null);
  const [exposeOpen, setExposeOpen] = useState(false);
  const [saveOpen, setSaveOpen] = useState(false);
  const [approval, setApproval] = useState<{ kind: "approve" | "reject"; operationId: string } | null>(null);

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
  const canApprove = hasPermission(user, "apps.approve");
  const canGateway = hasPermission(user, "gateway.write");
  const hasApplied = summary.appliedRevisionNumber !== null;
  const gatewayHealth = autoGateway.data
    ? gatewayLabels.health(autoGateway.data.lastHealthStatus)
    : null;

  return (
    <div className="workspace-page apps-workspace">
      <Link className="apps-back" to="/nodes/deployments">
        <ArrowLeft size={16} aria-hidden="true" /> {t("apps.deployments.detail.back")}
      </Link>

      <header className="f-workspace-heading">
        <div>
          <h1>{summary.name}</h1>
          <p>{summary.packageName} <span className="mono">{summary.packageVersion}</span> · {summary.nodeName}</p>
          {autoGateway.data && gatewayHealth ? (
            <p className="apps-gateway">
              <Network size={14} aria-hidden="true" />
              <Link
                className="workspace-record-link"
                to={`/gateway/registry?dep=${autoGateway.data.id}`}
                title={t("apps.deployments.detail.gatewayOpen")}
              >
                {t("apps.deployments.detail.gateway")} · {autoGateway.data.name}
              </Link>
              <GatewayStatusBadge status={gatewayHealth.status}>{gatewayHealth.label}</GatewayStatusBadge>
            </p>
          ) : null}
        </div>
        <div className="f-workspace-actions apps-heading-status">
          <StatusBadge tone={labels.statusTone(summary.status)}>{labels.status(summary.status)}</StatusBadge>
          <StatusBadge tone={labels.healthTone(summary.health)}>{labels.health(summary.health)}</StatusBadge>
        </div>
      </header>

      <div className="workspace-toolbar apps-toolbar">
        <Button variant="quiet" size="small" busy={check.isPending} onClick={() => check.mutate()}>
          {t("apps.deployments.detail.check")}
        </Button>
        {canGateway ? (
          <Button variant="secondary" size="small" onClick={() => setExposeOpen(true)}>
            {t("apps.expose.action")}
          </Button>
        ) : null}
        {canDeploy ? (
          <Button variant="quiet" size="small" onClick={() => setSaveOpen(true)}>
            {t("savePackage.action")}
          </Button>
        ) : null}
        {canDeploy && hasApplied && (
          <>
            <Button variant="quiet" size="small" onClick={() => setAction("upgrade")}>{t("apps.operation.upgrade")}</Button>
            <Button variant="quiet" size="small" onClick={() => setAction("reconfigure")}>{t("apps.operation.reconfigure")}</Button>
            <Button variant="quiet" size="small" onClick={() => setAction("rollback")}>{t("apps.operation.rollback")}</Button>
          </>
        )}
        {canDeploy && summary.status === "stopped" && (
          <Button variant="quiet" size="small" busy={simple.isPending} onClick={() => simple.mutate("start")}>
            {t("apps.operation.start")}
          </Button>
        )}
        {canDeploy && hasApplied && summary.status !== "stopped" && summary.status !== "removing" && (
          <Button variant="quiet" size="small" busy={simple.isPending} onClick={() => simple.mutate("stop")}>
            {t("apps.operation.stop")}
          </Button>
        )}
        {canDeploy && (
          <Button variant="danger" size="small" onClick={() => setAction("remove")}>{t("apps.operation.remove")}</Button>
        )}
      </div>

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
            onApprove={canApprove ? (operationId) => setApproval({ kind: "approve", operationId }) : () => undefined}
            onReject={canApprove ? (operationId) => setApproval({ kind: "reject", operationId }) : () => undefined}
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
          message={t(approval.kind === "approve" ? "apps.operation.confirmApprove" : "apps.operation.confirmReject")}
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
