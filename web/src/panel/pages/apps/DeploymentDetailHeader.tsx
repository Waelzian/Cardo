import { ArrowLeft, Network } from "lucide-react";
import { Link } from "react-router-dom";
import type { AppDeploymentSummary, DeploymentSummary } from "@/shared/api/types";
import { ActionMenu, type ActionMenuItem } from "@/shared/components/ui/ActionMenu";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { GatewayStatusBadge } from "../gateway/shared/GatewayBadges";
import { useGatewayLabels } from "../gateway/shared/gatewayFormat";
import type { DeploymentAction } from "./DeploymentActionDialog";
import { useAppLabels } from "./appsFormat";

export function DeploymentDetailHeader({
  summary,
  autoGateway,
  canDeploy,
  canWrite,
  canGateway,
  hasApplied,
  checkBusy,
  simpleBusy,
  onCheck,
  onExpose,
  onSave,
  onAction,
  onStart,
  onStop,
}: {
  summary: AppDeploymentSummary;
  autoGateway: DeploymentSummary | null | undefined;
  canDeploy: boolean;
  canWrite: boolean;
  canGateway: boolean;
  hasApplied: boolean;
  checkBusy: boolean;
  simpleBusy: boolean;
  onCheck: () => void;
  onExpose: () => void;
  onSave: () => void;
  onAction: (action: DeploymentAction) => void;
  onStart: () => void;
  onStop: () => void;
}) {
  const { t } = useI18n();
  const labels = useAppLabels();
  const gatewayLabels = useGatewayLabels();
  const gatewayHealth = autoGateway
    ? gatewayLabels.health(autoGateway.lastHealthStatus)
    : null;

  const menuItems: ActionMenuItem[] = [];
  if (canWrite) {
    menuItems.push({ key: "save", label: t("savePackage.action"), onSelect: onSave });
  }
  if (canDeploy && hasApplied) {
    menuItems.push(
      { key: "upgrade", label: t("apps.operation.upgrade"), onSelect: () => onAction("upgrade") },
      { key: "rollback", label: t("apps.operation.rollback"), onSelect: () => onAction("rollback") },
    );
  }
  if (canDeploy) {
    menuItems.push({
      key: "remove",
      label: t("apps.operation.remove"),
      danger: true,
      onSelect: () => onAction("remove"),
    });
  }

  return (
    <>
      <Link className="apps-back" to="/apps/deployments">
        <ArrowLeft size={16} aria-hidden="true" /> {t("apps.deployments.detail.back")}
      </Link>

      <header className="f-workspace-heading">
        <div>
          <h1>{summary.name}</h1>
          <p>{summary.packageName} <span className="mono">{summary.packageVersion}</span> · {summary.nodeName}</p>
          {autoGateway && gatewayHealth ? (
            <p className="apps-gateway">
              <Network size={14} aria-hidden="true" />
              <Link
                className="workspace-record-link"
                to={`/gateway/registry?dep=${autoGateway.id}`}
                title={t("apps.deployments.detail.gatewayOpen")}
              >
                {t("apps.deployments.detail.gateway")} · {autoGateway.name}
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
        {canDeploy ? (
          <Button variant="quiet" size="small" busy={checkBusy} onClick={onCheck}>
            {t("apps.deployments.detail.check")}
          </Button>
        ) : null}
        {canGateway ? (
          <Button variant="secondary" size="small" onClick={onExpose}>
            {t("apps.expose.action")}
          </Button>
        ) : null}
        {canDeploy && summary.status === "stopped" && (
          <Button variant="quiet" size="small" busy={simpleBusy} onClick={onStart}>
            {t("apps.operation.start")}
          </Button>
        )}
        {canDeploy && hasApplied && summary.status !== "stopped" && summary.status !== "removing" && (
          <Button variant="quiet" size="small" busy={simpleBusy} onClick={onStop}>
            {t("apps.operation.stop")}
          </Button>
        )}
        {canDeploy && hasApplied && (
          <Button variant="quiet" size="small" onClick={() => onAction("reconfigure")}>
            {t("apps.operation.reconfigure")}
          </Button>
        )}
        {menuItems.length > 0 ? (
          <ActionMenu
            label={t("common.actions")}
            ariaLabel={`${summary.name} ${t("common.actions")}`}
            items={menuItems}
          />
        ) : null}
      </div>
    </>
  );
}
