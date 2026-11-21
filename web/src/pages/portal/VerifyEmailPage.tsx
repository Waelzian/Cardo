import { useMutation } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { accountApi, authApi, errorMessage } from "@/api";
import { PortalShell } from "@/components/portal/PortalShell";
import { useI18n } from "@/i18n/I18nProvider";

export function VerifyEmailPage() {
  const { t } = useI18n();
  const { token } = useParams();
  const started = useRef(false);
  const [resendName, setResendName] = useState("");
  const [resendMessage, setResendMessage] = useState<string | null>(null);

  const verify = useMutation({
    mutationFn: (value: string) => authApi.verifyEmail(value),
  });

  useEffect(() => {
    if (token && !started.current) {
      started.current = true;
      verify.mutate(token);
    }
  }, [token, verify]);

  const resend = useMutation({
    mutationFn: () => authApi.resendVerification(resendName.trim()),
    onSuccess: () => setResendMessage(t("auth.resendSent")),
    onError: (error) => setResendMessage(errorMessage(error)),
  });

  if (!token) {
    return (
      <PortalShell
        title={t("auth.verifyEmailTitle")}
        footer={<Link className="link-button" to="/login">{t("auth.signIn")}</Link>}
      >
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault();
            resend.mutate();
          }}
        >
          <div className="field-group">
            <label htmlFor="verify-username">{t("auth.userName")}</label>
            <div className="field">
              <input
                id="verify-username"
                value={resendName}
                onChange={(event) => setResendName(event.target.value)}
              />
            </div>
          </div>
          <button
            type="submit"
            className="btn btn-primary btn-block"
            disabled={resend.isPending || !resendName.trim()}
          >
            {t("auth.resendVerification")}
          </button>
          {resendMessage ? <p className="muted" style={{ margin: 0 }}>{resendMessage}</p> : null}
        </form>
      </PortalShell>
    );
  }

  return (
    <PortalShell
      title={t("auth.verifyEmailTitle")}
      footer={<Link className="link-button" to="/login">{t("auth.signIn")}</Link>}
    >
      {verify.isPending ? (
        <div className="loading-block">
          <span className="spinner" aria-hidden="true" />
          {t("auth.verifyEmailVerifying")}
        </div>
      ) : verify.isSuccess ? (
        <div className="notice">{t("auth.verifyEmailSuccess")}</div>
      ) : verify.isError ? (
        <div className="notice notice--error" role="alert">
          {t("auth.verifyEmailFailed")}
        </div>
      ) : null}
    </PortalShell>
  );
}

export function EmailChangeVerifyPage() {
  const { t } = useI18n();
  const { token } = useParams();
  const started = useRef(false);
  const [message, setMessage] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);

  const verify = useMutation({
    mutationFn: (value: string) => accountApi.verifyEmailChange(value),
    onSuccess: (result) => setMessage(result.message),
    onError: (error) => {
      setFailed(true);
      setMessage(errorMessage(error));
    },
  });

  useEffect(() => {
    if (token && !started.current) {
      started.current = true;
      verify.mutate(token);
    }
  }, [token, verify]);

  return (
    <PortalShell
      title={t("account.emailChange")}
      footer={<Link className="link-button" to="/account/profile">{t("nav.accountProfile")}</Link>}
    >
      {verify.isPending ? (
        <div className="loading-block">
          <span className="spinner" aria-hidden="true" />
          {t("auth.verifyEmailVerifying")}
        </div>
      ) : (
        <div className={`notice${failed ? " notice--error" : ""}`} role="status">
          {message ?? t("auth.verifyEmailFailed")}
        </div>
      )}
    </PortalShell>
  );
}
