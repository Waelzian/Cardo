import { useMutation } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { accountApi, authApi, errorMessage } from "@/portal/api";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/shared/components/focus/FocusTask";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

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

  const signIn = <Link className="f-task-quiet" to="/login">{t("auth.signIn")}</Link>;

  if (!token) {
    return (
      <FocusPortalShell>
        <FocusTask
          title={t("auth.verifyEmailTitle")}
          onSubmit={(event) => {
            event.preventDefault();
            if (resendName.trim()) resend.mutate();
          }}
          actions={(
            <>
              <FocusSubmit disabled={resend.isPending || !resendName.trim()}>
                {resend.isPending ? t("common.loading") : t("auth.resendVerification")}
              </FocusSubmit>
              {signIn}
            </>
          )}
        >
          <FormField id="verify-username" label={t("auth.userName")}>
            <Input
              value={resendName}
              onChange={(event) => setResendName(event.target.value)}
              autoComplete="username"
            />
          </FormField>
          {resendMessage ? <p className="f-task-note" role="status">{resendMessage}</p> : null}
        </FocusTask>
      </FocusPortalShell>
    );
  }

  return (
    <FocusPortalShell>
      <FocusTask title={t("auth.verifyEmailTitle")} actions={signIn}>
        {verify.isPending ? (
          <p className="f-task-note" role="status">{t("auth.verifyEmailVerifying")}</p>
        ) : verify.isSuccess ? (
          <p className="f-notice" role="status">{t("auth.verifyEmailSuccess")}</p>
        ) : (
          <p className="f-task-alert" role="alert">{t("auth.verifyEmailFailed")}</p>
        )}
      </FocusTask>
    </FocusPortalShell>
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
    <FocusPortalShell>
      <FocusTask
        title={t("account.emailChange")}
        actions={<Link className="f-task-quiet" to="/account/profile">{t("nav.accountProfile")}</Link>}
      >
        {verify.isPending ? (
          <p className="f-task-note" role="status">{t("auth.verifyEmailVerifying")}</p>
        ) : (
          <p className={failed ? "f-task-alert" : "f-notice"} role="status">
            {message ?? t("auth.verifyEmailFailed")}
          </p>
        )}
      </FocusTask>
    </FocusPortalShell>
  );
}
