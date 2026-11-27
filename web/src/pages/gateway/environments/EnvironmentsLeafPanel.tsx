import type {
  DeploymentProbe,
  DeploymentSummary,
  GatewayEnvironment,
} from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";
import { DeploymentLeaf } from "./DeploymentLeaf";
import { EnvironmentLeaf } from "./EnvironmentLeaf";

export function EnvironmentsLeafPanel({
  tab,
  environment,
  deployment,
  probe,
  canWrite,
  canOffline,
  probing,
  onEditEnv,
  onDeleteEnv,
  onEditDep,
  onRotateDep,
  onProbeDep,
  onCloneDep,
  onOfflineDep,
  onSecurityDep,
}: {
  tab: "environments" | "deployments";
  environment: GatewayEnvironment | null;
  deployment: DeploymentSummary | null;
  probe?: DeploymentProbe;
  canWrite: boolean;
  canOffline: boolean;
  probing: boolean;
  onEditEnv: () => void;
  onDeleteEnv: () => void;
  onEditDep: () => void;
  onRotateDep: () => void;
  onProbeDep: () => void;
  onCloneDep: () => void;
  onOfflineDep: () => void;
  onSecurityDep: () => void;
}) {
  const { t } = useI18n();

  if (tab === "environments" && environment) {
    return (
      <EnvironmentLeaf
        key={environment.id}
        environment={environment}
        canWrite={canWrite}
        onEdit={onEditEnv}
        onDelete={onDeleteEnv}
      />
    );
  }

  if (tab === "deployments" && deployment) {
    return (
      <DeploymentLeaf
        key={deployment.id}
        deployment={deployment}
        probe={probe}
        canWrite={canWrite}
        canOffline={canOffline}
        probing={probing}
        onEdit={onEditDep}
        onRotate={onRotateDep}
        onProbe={onProbeDep}
        onClone={onCloneDep}
        onOffline={onOfflineDep}
        onSecurity={onSecurityDep}
      />
    );
  }

  return (
    <aside className="leaf leaf-empty">
      <h2>{t("gateway.environments.deploymentEmpty")}</h2>
      <p>{t("gateway.noDeploymentHint")}</p>
    </aside>
  );
}
