import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router-dom";
import { ApiError, authApi, errorMessage } from "@/portal/api";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/shared/components/focus/FocusTask";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function RegisterPage() {
  const { t } = useI18n();
  const [userName, setUserName] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState(false);
  const [resendName, setResendName] = useState("");
  const [resendMessage, setResendMessage] = useState<string | null>(null);

  const registration = useQuery({
    queryKey: ["registration-status"],
    queryFn: authApi.registrationStatus,
    retry: false,
  });
  const policy = useQuery({
    queryKey: ["security-policy"],
    queryFn: authApi.publicSecurityPolicy,
    retry: false,
    staleTime: 60_000,
  });

  const register = useMutation({
    mutationFn: () =>
      authApi.register({
        userName: userName.trim(),
        displayName: displayName.trim(),
        email: email.trim(),
        password,
      }),
    onSuccess: () => {
      setDone(true);
      setResendName(userName.trim());
    },
    onError: (err) => setError(registerError(err, t)),
  });

  const resend = useMutation({
    mutationFn: () => authApi.resendVerification(resendName.trim()),
    onSuccess: () => setResendMessage(t("auth.resendSent")),
    onError: (err) => setResendMessage(errorMessage(err)),
  });

  const signIn = <Link className="f-task-quiet" to="/login">{t("auth.signIn")}</Link>;

  if (done) {
    return (
      <FocusPortalShell>
        <FocusTask
          title={t("auth.registerTitle")}
          onSubmit={(event) => {
            event.preventDefault();
            if (resendName.trim()) resend.mutate();
          }}
          actions={<FocusSubmit disabled={resend.isPending || !resendName.trim()}>
            {resend.isPending ? t("common.loading") : t("auth.resendVerification")}
          </FocusSubmit>}
        >
          <p className="f-notice" role="status">{t("auth.registerSuccess")}</p>
          <FormField id="resend-user" label={t("auth.userName")}>
            <Input
              value={resendName}
              onChange={(event) => setResendName(event.target.value)}
              autoComplete="username"
            />
          </FormField>
          {resendMessage ? <p className="f-task-note" role="status">{resendMessage}</p> : null}
          {signIn}
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (registration.isLoading) {
    return (
      <FocusPortalShell>
        <FocusTask title={t("auth.registerTitle")}>
          <p className="f-task-note" role="status">{t("common.loading")}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  const canRegister = registration.data?.enabled && registration.data?.emailDeliveryAvailable;
  const minLength = policy.data?.passwordMinLength ?? 8;

  if (!canRegister) {
    return (
      <FocusPortalShell>
        <FocusTask title={t("auth.registerTitle")} actions={signIn}>
          <p className="f-notice" role="status">{t("auth.registerDisabled")}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  const submitDisabled = register.isPending
    || !userName.trim()
    || !displayName.trim()
    || !email.trim()
    || !password;

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("auth.registerTitle")}
        description={t("auth.registerSubtitle")}
        onSubmit={(event) => {
          event.preventDefault();
          setError(null);
          if (password !== confirm) {
            setError(t("auth.passwordMismatch"));
            return;
          }
          register.mutate();
        }}
        actions={(
          <>
            <FocusSubmit disabled={submitDisabled}>
              {register.isPending ? t("auth.registering") : t("auth.registerSubmit")}
            </FocusSubmit>
            {signIn}
          </>
        )}
      >
        {error ? <p className="f-task-alert" role="alert">{error}</p> : null}
        <FormField id="register-username" label={t("auth.userName")}>
          <Input
            value={userName}
            onChange={(event) => setUserName(event.target.value)}
            autoComplete="username"
            required
            maxLength={64}
          />
        </FormField>
        <FormField id="register-name" label={t("auth.displayName")}>
          <Input
            value={displayName}
            onChange={(event) => setDisplayName(event.target.value)}
            autoComplete="name"
            required
            maxLength={128}
          />
        </FormField>
        <FormField id="register-email" label={t("auth.email")}>
          <Input
            type="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            autoComplete="email"
            required
          />
        </FormField>
        <FormField
          id="register-password"
          label={t("auth.password")}
          hint={t("auth.passwordHint", { min: minLength })}
        >
          <Input
            type="password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            autoComplete="new-password"
            minLength={minLength}
            required
          />
        </FormField>
        <FormField id="register-confirm" label={t("auth.confirmPassword")}>
          <Input
            type="password"
            value={confirm}
            onChange={(event) => setConfirm(event.target.value)}
            autoComplete="new-password"
            required
          />
        </FormField>
      </FocusTask>
    </FocusPortalShell>
  );
}

function registerError(error: unknown, t: (key: "auth.registerDisabled") => string): string {
  if (error instanceof ApiError) {
    switch (error.code) {
      case "registration_disabled":
        return t("auth.registerDisabled");
      case "duplicate_user_name":
      case "duplicate_email":
      case "weak_password":
      case "email_unavailable":
      case "email_send_failed":
        return error.message;
      default:
        return errorMessage(error);
    }
  }

  return errorMessage(error);
}
