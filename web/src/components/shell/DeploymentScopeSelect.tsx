import { useLocation } from "react-router-dom";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useI18n } from "@/i18n/I18nProvider";

/**
 * Environment + deployment selector. It is the only gateway scope control in the
 * shell; every gateway page reads the same URL scope instead of keeping its own.
 */
export function DeploymentScopeSelect() {
  const { t } = useI18n();
  const { pathname } = useLocation();
  const scope = useDeploymentScope();

  if (!pathname.startsWith("/gateway")) {
    return null;
  }

  if (scope.loading && scope.environments.length === 0) {
    return <span className="top-scope is-loading">{t("common.loading")}</span>;
  }

  if (scope.environments.length === 0) {
    return <span className="top-scope is-empty">{t("gateway.noEnvironment")}</span>;
  }

  return (
    <div className="top-scope" aria-label={t("gateway.scope")}>
      <label>
        <span className="sr-only">{t("gateway.environment")}</span>
        <select
          value={scope.envId ?? ""}
          onChange={(event) => scope.setEnv(event.target.value)}
        >
          {scope.environments.map((environment) => (
            <option key={environment.id} value={environment.id}>
              {environment.name}
            </option>
          ))}
        </select>
      </label>

      <i aria-hidden="true">/</i>

      <label>
        <span className="sr-only">{t("gateway.deployment")}</span>
        <select
          value={scope.depId ?? ""}
          onChange={(event) => scope.setDep(event.target.value)}
          disabled={scope.deployments.length === 0}
        >
          {scope.deployments.length === 0 ? (
            <option value="">{t("gateway.noDeployment")}</option>
          ) : (
            scope.deployments.map((deployment) => (
              <option key={deployment.id} value={deployment.id}>
                {deployment.name}
              </option>
            ))
          )}
        </select>
      </label>
    </div>
  );
}
