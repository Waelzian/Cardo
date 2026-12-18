import { useEnvironmentScope } from "@/panel/hooks/environmentScope";
import { Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./TopBar.css";

const TIER_SHORT: Record<string, string> = {
  production: "prod",
  staging: "staging",
  development: "dev",
};

/** 顶部全局项目/环境切换器；切换后通过全局 X-Cardo-Environment 请求头生效。 */
export function EnvironmentScopeSelect() {
  const { t } = useI18n();
  const { environments, current, environmentId, loading, setEnvironmentId } = useEnvironmentScope();

  if (loading && environments.length === 0) {
    return <span className="shell-scope-status" role="status">{t("common.loading")}</span>;
  }

  if (environments.length === 0) {
    return <span className="shell-scope-status" role="status">{t("workspaces.noEnv")}</span>;
  }

  return (
    <div className="shell-scope" role="group" aria-label={t("top.scopeEnv")}>
      <label>
        <span>{t("top.scopeEnv")}</span>
        <Select
          value={environmentId ?? ""}
          title={current ? `${current.projectName} / ${current.name}` : undefined}
          onChange={(event) => setEnvironmentId(event.target.value)}
        >
          {environments.map((env) => (
            <option key={env.id} value={env.id}>
              {`${env.projectName} / ${env.name} (${TIER_SHORT[env.tier] ?? env.tier})`}
            </option>
          ))}
        </Select>
      </label>
    </div>
  );
}
