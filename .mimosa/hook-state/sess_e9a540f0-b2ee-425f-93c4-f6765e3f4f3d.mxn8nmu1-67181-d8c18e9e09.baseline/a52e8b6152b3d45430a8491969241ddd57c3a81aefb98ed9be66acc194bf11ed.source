import { Link } from "react-router-dom";
import { FocusPortalShell, FocusTask } from "@/shared/components/focus/FocusTask";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useSession } from "@/portal/hooks/session";

export function PublicNotFoundPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const target = user ? "/account/profile" : "/login";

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
