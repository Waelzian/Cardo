import { useQuery } from "@tanstack/react-query";
import { accountApi, errorMessage } from "@/portal/api";
import { Button } from "@/shared/components/ui/Button";
import { ListSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PasskeyCard } from "./PasskeyCard";
import { PasswordCard } from "./PasswordCard";
import { RecoveryCodesCard } from "./RecoveryCodesCard";
import { TotpCard } from "./TotpCard";
import "./AccountWorkspace.css";

export function SecurityPage() {
  const { t } = useI18n();
  const security = useQuery({ queryKey: ["account-security"], queryFn: accountApi.security });

  if (security.isLoading) {
    return <ListSkeleton label={t("common.loading")} rows={5} />;
  }

  if (security.isError || !security.data) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("common.loadFailed")}</h2>
        <p>{errorMessage(security.error)}</p>
        <Button size="small" onClick={() => { void security.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  const data = security.data;

  function refresh() {
    void security.refetch();
  }

  return (
    <>
      <section className="f-workspace-section">
        <header className="account-section-head">
          <div>
            <h2>{t("account.mfaTitle")}</h2>
            <p>{t("account.sensitiveHint")}</p>
          </div>
          {data.mfaRequired ? <StatusBadge tone="warning">{t("account.mfaRequired")}</StatusBadge> : null}
        </header>
        <dl className="f-meta account-section-body">
          <div>
            <dt>{t("account.mfaPolicy")}</dt>
            <dd>
              {data.mfaPolicy === "required"
                ? t("settings.mfaRequired")
                : data.mfaPolicy === "optional"
                  ? t("settings.mfaOptional")
                  : t("settings.mfaDisabled")}
            </dd>
          </div>
          <div>
            <dt>{t("common.status")}</dt>
            <dd>
              {data.mfaMethods
                .map((method) => (method === "totp" ? t("account.totp") : t("account.passkeys")))
                .join(" · ") || t("common.none")}
            </dd>
          </div>
        </dl>
      </section>

      <PasswordCard />
      <TotpCard security={data} onChanged={refresh} />
      <PasskeyCard security={data} onChanged={refresh} />
      {data.mfaMethods.length > 0 || data.recoveryCodesRemaining > 0 ? (
        <RecoveryCodesCard security={data} onChanged={refresh} />
      ) : null}
    </>
  );
}
