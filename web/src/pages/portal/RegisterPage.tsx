import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router-dom";
import { ApiError, authApi, errorMessage } from "@/api";
import { PortalShell } from "@/components/portal/PortalShell";
import { useI18n } from "@/i18n/I18nProvider";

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

  const minLength = policy.data?.passwordMinLength ?? 8;
  const canRegister = registration.data?.enabled && registration.data?.emailDeliveryAvailable;

  return (
    <PortalShell
      title={t("auth.registerTitle")}
      subtitle={t("auth.registerSubtitle")}
      footer={
        <Link className="link-button" to="/login">
          {t("auth.signIn")}
        </Link>
      }
    >
      {done ? (
        <div className="stack">
          <div className="notice">{t("auth.registerSuccess")}</div>
          <div className="field-group">
            <label htmlFor="resend-user">{t("auth.userName")}</label>
            <div className="field">
              <input
                id="resend-user"
                value={resendName}
                onChange={(event) => setResendName(event.target.value)}
              />
            </div>
          </div>
          <button
            type="button"
            className="btn btn-block"
            onClick={() => resend.mutate()}
            disabled={resend.isPending || !resendName.trim()}
          >
            {t("auth.resendVerification")}
          </button>
          {resendMessage ? <p className="muted" style={{ margin: 0 }}>{resendMessage}</p> : null}
        </div>
      ) : !canRegister ? (
        <div className="stack">
          <div className="notice">
            {!registration.data?.enabled
              ? t("auth.registerDisabled")
              : t("auth.registerSubtitle")}
          </div>
        </div>
      ) : (
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault();
            setError(null);
            if (password !== confirm) {
              setError(t("auth.passwordMismatch"));
              return;
            }
            register.mutate();
          }}
        >
          {error ? <div className="notice notice--error" role="alert">{error}</div> : null}

          <div className="field-group">
            <label htmlFor="register-username">{t("auth.userName")}</label>
            <div className="field">
              <input
                id="register-username"
                value={userName}
                onChange={(event) => setUserName(event.target.value)}
                autoComplete="username"
                required
              />
            </div>
          </div>

          <div className="field-group">
            <label htmlFor="register-name">{t("auth.displayName")}</label>
            <div className="field">
              <input
                id="register-name"
                value={displayName}
                onChange={(event) => setDisplayName(event.target.value)}
                required
              />
            </div>
          </div>

          <div className="field-group">
            <label htmlFor="register-email">{t("auth.email")}</label>
            <div className="field">
              <input
                id="register-email"
                type="email"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
                autoComplete="email"
                required
              />
            </div>
          </div>

          <div className="field-group">
            <label htmlFor="register-password">{t("auth.password")}</label>
            <div className="field">
              <input
                id="register-password"
                type="password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                autoComplete="new-password"
                minLength={minLength}
                required
              />
            </div>
            <span className="muted" style={{ fontSize: 10.5 }}>
              {t("auth.passwordHint", { min: minLength })}
            </span>
          </div>

          <div className="field-group">
            <label htmlFor="register-confirm">{t("auth.confirmPassword")}</label>
            <div className="field">
              <input
                id="register-confirm"
                type="password"
                value={confirm}
                onChange={(event) => setConfirm(event.target.value)}
                autoComplete="new-password"
                required
              />
            </div>
          </div>

          <button
            type="submit"
            className="btn btn-primary btn-block"
            disabled={register.isPending || !userName.trim() || !displayName.trim() || !email.trim() || !password}
          >
            {register.isPending ? t("auth.registering") : t("auth.registerSubmit")}
          </button>
        </form>
      )}
    </PortalShell>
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
