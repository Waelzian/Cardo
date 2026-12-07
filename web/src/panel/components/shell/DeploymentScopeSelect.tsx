import { useLocation } from "react-router-dom";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Select } from "@/shared/components/ui/FormControls";
import "./TopBar.css";

type ScopeOption = { id: string; name: string };

type DeploymentScopeFieldsProps = {
  deployments: readonly ScopeOption[];
  depId: string | null;
  onDeploymentChange: (id: string) => void;
};

/** Gateway instance selector; the URL (`?dep=`) is the only scope. */
export function DeploymentScopeSelect() {
  const { t } = useI18n();
  const { pathname } = useLocation();
  const scope = useDeploymentScope();

  const scoped = (pathname.startsWith("/gateway") && !pathname.startsWith("/gateway/registry"))
    || pathname === "/certificates/bindings";

  if (!scoped) {
    return null;
  }

  if (scope.loading && scope.deployments.length === 0) {
    return <span className="shell-scope-status" role="status">{t("common.loading")}</span>;
  }

  return (
    <DeploymentScopeFields
      deployments={scope.deployments}
      depId={scope.depId}
      onDeploymentChange={scope.setDep}
    />
  );
}

export function DeploymentScopeFields({
  deployments, depId, onDeploymentChange,
}: DeploymentScopeFieldsProps) {
  const { t } = useI18n();

  if (deployments.length === 0) {
    return <span className="shell-scope-status" role="status">{t("gateway.noDeployment")}</span>;
  }

  return (
    <div className="shell-scope" role="group" aria-label={t("gateway.scope")}>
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
