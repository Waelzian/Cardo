import { Link } from "react-router-dom";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** Empty state used when the URL scope has no environment or deployment. */
export function GatewayScopeEmpty({ needsDeployment = true }: { needsDeployment?: boolean }) {
  const { t } = useI18n();

  return (
    <EmptyState
      title={needsDeployment ? t("gateway.noDeployment") : t("gateway.noEnvironment")}
      description={needsDeployment ? t("gateway.noDeploymentHint") : t("gateway.environments.emptyHint")}
      action={(
        <Link className="f-button f-button--primary f-button--small" to="/gateway/environments">
          {t("gateway.manageEnvironments")}
        </Link>
      )}
    />
  );
}
