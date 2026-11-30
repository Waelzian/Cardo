import { Link } from "react-router-dom";
import { FocusPortalShell, FocusTask } from "@/components/portal/FocusTask";
import { EmptyState } from "@/components/ui/Feedback";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { homePathFor } from "@/lib/permissions";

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

export function PublicNotFoundPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const target = user ? homePathFor(user) : "/login";

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("notFound.title")}
        description={t("notFound.body")}
        actions={<Link className="f-task-quiet" to={target}>{t("common.back")}</Link>}
      />
    </FocusPortalShell>
  );
}
