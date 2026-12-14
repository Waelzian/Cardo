import { Link } from "react-router-dom";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { homePathFor } from "@/shared/lib/permissions";
import { useSession } from "@/panel/hooks/panelSession";

export function ForbiddenPage() {
  const { t } = useI18n();
  const { user } = useSession();

  return (
    <div className="f-state-page">
      <EmptyState
        headingLevel={1}
        title={`403 · ${t("notFound.forbiddenTitle")}`}
        description={t("notFound.forbiddenBody")}
        action={<Link className="f-button f-button--primary" to={homePathFor(user)}>{t("common.back")}</Link>}
      />
    </div>
  );
}

export function NotFoundPage() {
  const { t } = useI18n();
  const { user } = useSession();

  return (
    <div className="f-state-page">
      <EmptyState
        headingLevel={1}
        title={`404 · ${t("notFound.title")}`}
        description={t("notFound.body")}
        action={<Link className="f-button f-button--primary" to={homePathFor(user)}>{t("common.back")}</Link>}
      />
    </div>
  );
}
