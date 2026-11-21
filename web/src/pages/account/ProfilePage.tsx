import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage, fieldError } from "@/api";
import { LoadingBlock } from "@/components/layout/Field";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function ProfilePage() {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const { refresh } = useSession();
  const [displayName, setDisplayName] = useState("");
  const [email, setEmail] = useState("");
  const [initialized, setInitialized] = useState(false);
  const [profileError, setProfileError] = useState<unknown>(null);
  const [emailNotice, setEmailNotice] = useState<string | null>(null);
  const [emailError, setEmailError] = useState<unknown>(null);

  const profile = useQuery({ queryKey: ["account-profile"], queryFn: accountApi.profile });

  if (profile.data && !initialized) {
    setDisplayName(profile.data.displayName);
    setEmail(profile.data.email ?? "");
    setInitialized(true);
  }

  const saveProfile = useMutation({
    mutationFn: () => accountApi.updateProfile(displayName.trim()),
    onSuccess: () => {
      notify("success", t("account.profileSaved"));
      setProfileError(null);
      void refresh();
    },
    onError: (error) => {
      setProfileError(error);
      notify("error", errorMessage(error));
    },
  });

  const changeEmail = useMutation({
    mutationFn: () => accountApi.requestEmailChange(email.trim()),
    onSuccess: () => {
      setEmailNotice(t("account.emailChangeSent"));
      setEmailError(null);
    },
    onError: (error) => {
      setEmailError(error);
      setEmailNotice(null);
    },
  });

  if (profile.isLoading) {
    return <LoadingBlock label={t("common.loading")} />;
  }

  if (!profile.data) {
    return <div className="notice notice--error">{t("common.loadFailed")}</div>;
  }

  return (
    <div className="portal-grid">
      <section className="section span-2">
        <header className="section-head">
          <div>
            <h2>{t("account.profileTitle")}</h2>
            <p>{t("account.profileSubtitle")}</p>
          </div>
        </header>
        <div className="section-body">
          <div className="form-grid">
            <div className="field-group">
              <label htmlFor="account-username">{t("account.userName")}</label>
              <div className="field">
                <input id="account-username" value={profile.data.userName} disabled />
              </div>
            </div>
            <div className="field-group">
              <label htmlFor="account-email">{t("account.email")}</label>
              <div className="field">
                <input
                  id="account-email"
                  type="email"
                  value={email}
                  onChange={(event) => setEmail(event.target.value)}
                  disabled={!profile.data.canChangeEmail}
                />
              </div>
              <span className="muted" style={{ fontSize: 10.5 }}>
                {profile.data.emailVerified ? t("account.emailVerified") : t("account.emailUnverified")}
                {profile.data.canChangeEmail ? ` · ${t("account.emailChangeHint")}` : ""}
              </span>
              {profile.data.canChangeEmail ? (
                <div className="row">
                  <button
                    type="button"
                    className="btn btn-small"
                    onClick={() => changeEmail.mutate()}
                    disabled={changeEmail.isPending || !email.trim()}
                  >
                    {t("account.emailChange")}
                  </button>
                  {emailNotice ? <span className="muted">{emailNotice}</span> : null}
                </div>
              ) : null}
              {fieldError(emailError, "email") ? (
                <span className="field-error">{fieldError(emailError, "email")}</span>
              ) : null}
            </div>

            <div className="field-group">
              <label htmlFor="account-display-name">{t("account.displayName")}</label>
              <div className="field">
                <input
                  id="account-display-name"
                  value={displayName}
                  onChange={(event) => setDisplayName(event.target.value)}
                />
              </div>
              {fieldError(profileError, "displayName") ? (
                <span className="field-error">{fieldError(profileError, "displayName")}</span>
              ) : null}
            </div>

            <dl className="meta-grid">
              <div>
                <dt>{t("common.created")}</dt>
                <dd className="tnum">{formatDateTime(profile.data.createdAt, lang)}</dd>
              </div>
              <div>
                <dt>{t("users.lastLogin")}</dt>
                <dd className="tnum">{formatDateTime(profile.data.lastLoginAt, lang)}</dd>
              </div>
            </dl>
          </div>

          <div className="form-actions">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => saveProfile.mutate()}
              disabled={saveProfile.isPending || !displayName.trim()}
            >
              {saveProfile.isPending ? t("common.saving") : t("account.saveProfile")}
            </button>
          </div>
        </div>
      </section>
    </div>
  );
}
