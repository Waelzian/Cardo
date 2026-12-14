import { useEffect, useRef } from "react";
import { Link, Navigate } from "react-router-dom";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/shared/components/focus/FocusTask";
import { RecoveryCodesPanel } from "@/shared/components/ui/RecoveryCodes";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { isPasskeySupported } from "@/shared/lib/webauthn";
import { LoginEnrollmentForm } from "./LoginEnrollmentForm";
import { LoginPasswordFields } from "./LoginForms";
import { LoginMfaForm } from "./LoginMfaForm";
import { useLoginFlow } from "./useLoginFlow";

export function LoginPage() {
  const { t } = useI18n();
  const flow = useLoginFlow();
  const autoSubmitted = useRef("");

  useEffect(() => {
    const totpStep = (flow.mode === "mfa" && flow.mfaMethod === "totp")
      || (flow.mode === "enroll" && flow.enrollMethod === "totp");

    if (!totpStep || flow.busy) {
      return;
    }

    if (flow.code.length === 6) {
      if (autoSubmitted.current !== flow.code) {
        autoSubmitted.current = flow.code;
        void flow.submitCode();
      }
      return;
    }

    autoSubmitted.current = "";
  }, [flow.busy, flow.code, flow.enrollMethod, flow.mfaMethod, flow.mode, flow.submitCode]);

  if (flow.user && !flow.returnUrl && !flow.switching && !flow.reauth && !flow.recoveryCodes) {
    return <Navigate to="/account/profile" replace />;
  }

  if (flow.recoveryCodes) {
    return (
      <FocusPortalShell>
        <FocusTask
          title={t("recoveryCodes.title")}
          description={t("recoveryCodes.loginHint")}
          inlineActions
          onSubmit={(event) => {
            event.preventDefault();
            flow.acknowledgeRecoveryCodes();
          }}
          actions={<FocusSubmit>{t("recoveryCodes.saved")}</FocusSubmit>}
        >
          <RecoveryCodesPanel codes={flow.recoveryCodes} />
        </FocusTask>
      </FocusPortalShell>
    );
  }

  const authorizationRequest =
    flow.returnUrl && new URL(flow.returnUrl, window.location.origin).pathname === "/connect/authorize";
  const title = t(flow.isPassword ? "auth.loginTitle" : flow.mode === "mfa" ? "auth.mfaTitle" : "auth.enrollTitle");
  const subtitle = flow.isPassword
    ? t(authorizationRequest ? "auth.authorizationLoginSubtitle" : "auth.loginSubtitle")
    : t(flow.mode === "mfa" ? "auth.mfaSubtitle" : "auth.enrollSubtitle");

  const passkeyStep =
    (flow.mode === "mfa" && flow.mfaMethod === "passkey")
    || (flow.mode === "enroll" && flow.enrollMethod === "passkey");
  const submitLabel = flow.isPassword
    ? t(flow.busy ? "auth.signingIn" : "auth.signIn")
    : flow.mode === "mfa"
      ? t(flow.busy ? "auth.verifying" : "auth.verify")
      : t(flow.busy ? "auth.enrollCompleting" : "auth.enrollComplete");

  function submitCurrent() {
    if (flow.mode === "mfa" && flow.mfaMethod === "recovery") {
      void flow.submitRecovery();
    } else {
      void flow.submitCode();
    }
  }

  return (
    <FocusPortalShell>
      <FocusTask
        title={title}
        description={subtitle}
        inlineActions
        onSubmit={(event) => {
          event.preventDefault();
          if (!flow.submitDisabled) {
            flow.isPassword ? void flow.submitPassword() : submitCurrent();
          }
        }}
        actions={(
          <>
            {!passkeyStep ? <FocusSubmit disabled={flow.submitDisabled}>{submitLabel}</FocusSubmit> : null}
            {flow.isPassword && isPasskeySupported() ? (
              <button
                type="button"
                className="f-task-quiet"
                onClick={() => void flow.loginWithPasskey()}
                disabled={flow.busy}
              >
                {t("auth.usePasskey")}
              </button>
            ) : null}
            {flow.isPassword && flow.registration.data?.enabled ? (
              <div className="f-task-register">
                <Link className="f-task-quiet" to="/register">{t("auth.registerLink")}</Link>
                <p className="f-task-note f-task-note--small">{t("auth.registerSubtitle")}</p>
              </div>
            ) : null}
            {flow.mode === "mfa" ? (
              <button type="button" className="f-task-quiet" onClick={flow.backToPassword}>
                {t("auth.backToPassword")}
              </button>
            ) : null}
          </>
        )}
      >
        {flow.reauth || flow.switching ? (
          <p className="f-task-note">{t(flow.reauth ? "auth.loginExpired" : "auth.switching")}</p>
        ) : null}
        {flow.error ? <p className="f-task-alert" role="alert">{flow.error}</p> : null}
        {flow.isPassword ? (
          <LoginPasswordFields
            userName={flow.userName}
            password={flow.password}
            onUserName={flow.setUserName}
            onPassword={flow.setPassword}
          />
        ) : flow.mode === "mfa" ? (
          <LoginMfaForm
            methods={flow.methods}
            method={flow.mfaMethod}
            onMethod={(method) => {
              flow.setMfaMethod(method);
              flow.setCode("");
            }}
            code={flow.code}
            onCode={flow.setCode}
            passkeyBusy={flow.busy}
            onPasskey={() => void flow.verifyWithPasskey()}
          />
        ) : (
          <LoginEnrollmentForm
            methods={flow.methods}
            method={flow.enrollMethod}
            onMethod={(method) => {
              flow.setEnrollMethod(method);
              flow.setCode("");
            }}
            enrollment={flow.enrollment}
            code={flow.code}
            onCode={flow.setCode}
            passkeyBusy={flow.busy}
            onPasskey={() => void flow.enrollPasskey()}
          />
        )}
      </FocusTask>
    </FocusPortalShell>
  );
}
