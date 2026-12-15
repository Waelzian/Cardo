import { Link } from "react-router-dom";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** Empty state used when the URL scope has no gateway instance. */
export function GatewayScopeEmpty() {
  const { t } = useI18n();

  return (
    <EmptyState
      title={t("gateway.noDeployment")}
      description={t("gateway.noDeploymentHint")}
      action={(
        <Link className="f-button f-button--primary f-button--small" to="/gateway/registry">
          {t("gateway.registry.create")}
        </Link>
      )}
    />
  );
}
