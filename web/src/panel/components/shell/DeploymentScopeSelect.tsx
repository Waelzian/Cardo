import { useLocation } from "react-router-dom";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Select } from "@/shared/components/ui/FormControls";
import "./TopBar.css";

type ScopeOption = { id: string; name: string };

type DeploymentScopeFieldsProps = {
  environments: readonly ScopeOption[];
  deployments: readonly ScopeOption[];
  envId: string | null;
  depId: string | null;
  onEnvironmentChange: (id: string) => void;
  onDeploymentChange: (id: string) => void;
};

/** Environment + deployment selector driven by the existing URL scope. */
export function DeploymentScopeSelect() {
  const { t } = useI18n();
  const { pathname } = useLocation();
  const scope = useDeploymentScope();

  if (!pathname.startsWith("/gateway")
    || pathname.startsWith("/gateway/registry")
    || pathname === "/gateway/certificates") {
    return null;
  }

  if (scope.loading && scope.environments.length === 0) {
    return <span className="shell-scope-status" role="status">{t("common.loading")}</span>;
  }

  return (
    <DeploymentScopeFields
      environments={scope.environments}
      deployments={scope.deployments}
      envId={scope.envId}
      depId={scope.depId}
      onEnvironmentChange={scope.setEnv}
      onDeploymentChange={scope.setDep}
    />
  );
}

export function DeploymentScopeFields({
  environments, deployments, envId, depId, onEnvironmentChange, onDeploymentChange,
}: DeploymentScopeFieldsProps) {
  const { t } = useI18n();

  if (environments.length === 0) {
    return <span className="shell-scope-status" role="status">{t("gateway.noEnvironment")}</span>;
  }

  return (
    <div className="shell-scope" role="group" aria-label={t("gateway.scope")}>
      <label>
        <span>{t("top.scopeEnv")}</span>
        <Select
          value={envId ?? ""}
          title={environments.find((environment) => environment.id === envId)?.name}
          onChange={(event) => onEnvironmentChange(event.target.value)}
        >
          {environments.map((environment) => (
            <option key={environment.id} value={environment.id}>
              {environment.name}
            </option>
          ))}
        </Select>
      </label>
      <label>
        <span>{t("top.scopeDep")}</span>
        <Select
          value={depId ?? ""}
          title={deployments.find((deployment) => deployment.id === depId)?.name}
          onChange={(event) => onDeploymentChange(event.target.value)}
          disabled={deployments.length === 0}
        >
          {deployments.length === 0 ? (
            <option value="">{t("gateway.noDeployment")}</option>
          ) : (
            deployments.map((deployment) => (
              <option key={deployment.id} value={deployment.id}>
                {deployment.name}
              </option>
            ))
          )}
        </Select>
      </label>
    </div>
  );
}
