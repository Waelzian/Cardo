import { Button } from "@/shared/components/ui/Button";
import { FocusPortalShell, FocusTask } from "@/shared/components/focus/FocusTask";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** IdP 暂时不可用：保留 Cookie，不把用户送到登录页。 */
export function IdentityUnavailablePage({ onRetry }: { onRetry: () => void }) {
  const { t } = useI18n();

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("serviceUnavailable.title")}
        description={t("serviceUnavailable.body")}
        actions={<Button onClick={onRetry}>{t("common.retry")}</Button>}
      />
    </FocusPortalShell>
  );
}
