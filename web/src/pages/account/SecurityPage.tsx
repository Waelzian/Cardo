import { useQuery } from "@tanstack/react-query";
import { accountApi } from "@/api";
import { LoadingBlock } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { PasskeyCard } from "./PasskeyCard";
import { PasswordCard } from "./PasswordCard";
import { TotpCard } from "./TotpCard";

export function SecurityPage() {
  const { t } = useI18n();
  const security = useQuery({ queryKey: ["account-security"], queryFn: accountApi.security });

  if (security.isLoading) {
    return <LoadingBlock label={t("common.loading")} />;
  }

  if (!security.data) {
    return <div className="notice notice--error">{t("common.loadFailed")}</div>;
  }

  function refresh() {
    void security.refetch();
  }

  return (
    <div className="stack">
      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("account.mfaTitle")}</h2>
            <p>{t("account.sensitiveHint")}</p>
          </div>
          {security.data.mfaRequired ? (
            <span className="tag">{t("account.mfaRequired")}</span>
          ) : null}
        </header>
        <div className="section-body">
          <dl className="meta-grid">
            <div>
              <dt>{t("account.mfaPolicy")}</dt>
              <dd>
                {security.data.mfaPolicy === "required"
                  ? t("settings.mfaRequired")
                  : security.data.mfaPolicy === "optional"
                    ? t("settings.mfaOptional")
                    : t("settings.mfaDisabled")}
              </dd>
            </div>
            <div>
              <dt>{t("common.status")}</dt>
              <dd>
                {security.data.mfaMethods
                  .map((method) => (method === "totp" ? t("account.totp") : t("account.passkeys")))
                  .join(" · ") || t("common.none")}
              </dd>
            </div>
          </dl>
        </div>
      </section>

      <PasswordCard />
      <TotpCard security={security.data} onChanged={refresh} />
      <PasskeyCard security={security.data} onChanged={refresh} />
    </div>
  );
}
