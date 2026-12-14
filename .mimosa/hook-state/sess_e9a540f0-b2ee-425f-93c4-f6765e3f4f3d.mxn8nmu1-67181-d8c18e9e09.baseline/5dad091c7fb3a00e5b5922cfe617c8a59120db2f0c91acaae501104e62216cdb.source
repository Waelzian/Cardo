import { useSession } from "@/panel/hooks/panelSession";
import { Button } from "@/shared/components/ui/Button";
import { FocusPortalShell, FocusTask } from "@/shared/components/focus/FocusTask";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 已通过 IdP 登录，但账号没有任何控制面权限。 */
export function NoPanelAccessPage() {
  const { t } = useI18n();
  const { user, logout } = useSession();
  const accountUrl = user ? `${user.idpIssuer}/account/profile` : null;

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("panelNoAccess.title")}
        description={t("panelNoAccess.body")}
        actions={(
          <>
            {accountUrl ? (
              <Button
                onClick={() => window.location.assign(accountUrl)}
                className="f-task-primary"
              >
                {t("panelNoAccess.account")}
              </Button>
            ) : null}
            <Button variant="quiet" onClick={() => { void logout(); }}>
              {t("panelNoAccess.signOut")}
            </Button>
          </>
        )}
      />
    </FocusPortalShell>
  );
}
