import { Link } from "react-router-dom";
import { useI18n } from "@/i18n/I18nProvider";

/** Empty state used when the URL scope has no environment or deployment. */
export function GatewayScopeEmpty({ needsDeployment = true }: { needsDeployment?: boolean }) {
  const { t } = useI18n();

  return (
    <div className="table-empty">
      <h2>{needsDeployment ? t("gateway.noDeployment") : t("gateway.noEnvironment")}</h2>
      <p>{needsDeployment ? t("gateway.noDeploymentHint") : t("gateway.environments.emptyHint")}</p>
      <Link className="btn btn-small" to="/gateway/environments">
        {t("gateway.manageEnvironments")}
      </Link>
    </div>
  );
}
