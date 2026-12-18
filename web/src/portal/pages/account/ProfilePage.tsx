import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage, fieldError } from "@/portal/api";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/portal/hooks/session";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import "./AccountWorkspace.css";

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
    return <FormSkeleton label={t("common.loading")} fields={4} />;
  }

  if (profile.isError || !profile.data) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("common.loadFailed")}</h2>
        <p>{errorMessage(profile.error)}</p>
        <Button size="small" onClick={() => { void profile.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  const data = profile.data;
  const emailFieldError = fieldError(emailError, "email");
  const displayFieldError = fieldError(profileError, "displayName");

  return (
    <WorkspaceSection title={t("account.profileTitle")} description={t("account.profileSubtitle")}>
      <form
        noValidate
        className="f-form-grid"
        onSubmit={(event) => {
          event.preventDefault();
          if (displayName.trim()) saveProfile.mutate();
        }}
      >
        <FormField id="account-username" label={t("account.userName")}>
          <Input value={data.userName} disabled autoComplete="username" />
        </FormField>

        <FormField id="account-display-name" label={t("account.displayName")} error={displayFieldError}>
          <Input
            value={displayName}
            onChange={(event) => setDisplayName(event.target.value)}
            autoComplete="name"
            maxLength={128}
          />
        </FormField>

        <div className="f-span-2">
          <div className="account-email-row">
            <FormField
              id="account-email"
              label={t("account.email")}
              hint={[
                data.emailVerified ? t("account.emailVerified") : t("account.emailUnverified"),
                data.canChangeEmail ? t("account.emailChangeHint") : null,
              ].filter(Boolean).join(" · ")}
              error={emailFieldError}
            >
              <Input
                type="email"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
                disabled={!data.canChangeEmail}
                autoComplete="email"
              />
            </FormField>
            {data.canChangeEmail ? (
              <Button
                busy={changeEmail.isPending}
                disabled={!email.trim()}
                onClick={() => changeEmail.mutate()}
              >
                {t("account.emailChange")}
              </Button>
            ) : null}
          </div>
          {emailNotice ? <p className="f-notice account-email-notice" role="status">{emailNotice}</p> : null}
          {emailError && !emailFieldError ? (
            <p className="f-form-error" role="alert">{errorMessage(emailError)}</p>
          ) : null}
        </div>

        <dl className="f-meta f-span-2">
          <div>
            <dt>{t("common.created")}</dt>
            <dd>{formatDateTime(data.createdAt, lang)}</dd>
          </div>
          <div>
            <dt>{t("users.lastLogin")}</dt>
            <dd>{formatDateTime(data.lastLoginAt, lang)}</dd>
          </div>
        </dl>

        {profileError && !displayFieldError ? (
          <p className="f-form-error f-span-2" role="alert">{errorMessage(profileError)}</p>
        ) : null}

        <div className="account-actions f-span-2">
          <Button type="submit" busy={saveProfile.isPending} disabled={!displayName.trim()}>
            {t("account.saveProfile")}
          </Button>
        </div>
      </form>
    </WorkspaceSection>
  );
}
