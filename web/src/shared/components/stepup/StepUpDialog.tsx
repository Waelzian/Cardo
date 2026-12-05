import { useEffect, useState } from "react";
import { ApiError, accountApi, errorMessage, type StepUpRequirement } from "@/shared/api";
import {
  StepUpEnrollmentForm,
  StepUpVerifyForm,
  type StepUpMethod,
} from "@/shared/components/stepup/StepUpForms";
import { useStepUpMethods } from "@/shared/components/stepup/useStepUpMethods";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { describePasskeyError, getPasskeyAssertion } from "@/shared/lib/webauthn";

type Phase = "verify" | "enroll" | "enrollReauth";

type Props = {
  requirement: StepUpRequirement;
  /** 面板与 IdP 不同 origin，WebAuthn 断言只能由门户完成。 */
  allowPasskey?: boolean;
  onResolved: (verified: boolean) => void;
};

export function StepUpDialog({ requirement, allowPasskey = true, onResolved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [phase, setPhase] = useState<Phase>(
    requirement.error === "mfa_enrollment_required" ? "enroll" : "verify",
  );
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [reauthPassword, setReauthPassword] = useState("");
  const [reauthCode, setReauthCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);

  const {
    query: methods,
    availableMethods,
    method,
    setMethod,
    reauthMethods,
    reauthMethod,
    setReauthMethod,
  } = useStepUpMethods(
    requirement.required,
    phase === "verify" || phase === "enrollReauth",
    allowPasskey,
  );

  useEffect(() => {
    if (phase !== "enroll" || enrollment) {
      return;
    }

    let active = true;
    setBusy(true);

    accountApi
      .beginTotp()
      .then((result) => {
        if (active) {
          setEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
        }
      })
      .catch((err) => {
        if (active) {
          setError(errorMessage(err));
        }
      })
      .finally(() => {
        if (active) {
          setBusy(false);
        }
      });

    return () => {
      active = false;
    };
  }, [phase, enrollment]);

  async function performStepUp(stepUpMethod: StepUpMethod, currentPassword: string, oneTimeCode: string) {
    if (stepUpMethod === "pwd") {
      await accountApi.stepUp({ method: "pwd", password: currentPassword });
    } else if (stepUpMethod === "otp") {
      await accountApi.stepUp({ method: "otp", code: oneTimeCode.trim() });
    } else if (stepUpMethod === "recovery") {
      await accountApi.stepUp({ method: "recovery", code: oneTimeCode.trim() });
    } else {
      const begin = await accountApi.beginStepUpPasskey();
      const assertion = await getPasskeyAssertion(begin.options);
      await accountApi.stepUp({ method: "fido", ceremonyId: begin.ceremonyId, assertion });
    }
  }

  async function verify() {
    setBusy(true);
    setError(null);

    try {
      await performStepUp(method, password, code);
      onResolved(true);
    } catch (err) {
      setError(
        err instanceof DOMException || method === "fido"
          ? describePasskeyError(err)
          : errorMessage(err),
      );
    } finally {
      setBusy(false);
    }
  }

  function restartEnrollment(err: unknown) {
    setPhase("enroll");
    setEnrollment(null);
    setCode("");
    setError(errorMessage(err));
  }

  async function confirmEnrollment() {
    setBusy(true);
    setError(null);

    try {
      // 再验证失败要留在本弹窗内处理，不能让全局拦截器顶掉绑定流程。
      await accountApi.confirmTotp(code.trim(), { allowStepUp: false });
      notify("success", t("account.totpBoundSuccess"));
      onResolved(true);
    } catch (err) {
      if (err instanceof ApiError && err.code === "reauth_required") {
        setPhase("enrollReauth");
        setReauthPassword("");
        setReauthCode("");
      } else if (err instanceof ApiError && err.code === "enrollment_expired") {
        restartEnrollment(err);
      } else {
        setError(errorMessage(err));
      }
    } finally {
      setBusy(false);
    }
  }

  async function reauthAndConfirm() {
    setBusy(true);
    setError(null);

    try {
      await performStepUp(reauthMethod, reauthPassword, reauthCode);
    } catch (err) {
      setError(
        err instanceof DOMException || reauthMethod === "fido"
          ? describePasskeyError(err)
          : errorMessage(err),
      );
      setBusy(false);
      return;
    }

    try {
      await accountApi.confirmTotp(code.trim(), { allowStepUp: false });
      notify("success", t("account.totpBoundSuccess"));
      onResolved(true);
    } catch (err) {
      if (err instanceof ApiError && err.code === "enrollment_expired") {
        restartEnrollment(err);
      } else {
        setPhase("enroll");
        setCode("");
        setError(errorMessage(err));
      }
    } finally {
      setBusy(false);
    }
  }

  const enrolling = phase === "enroll";
  const reauthenticating = phase === "enrollReauth";
  const title = enrolling ? t("stepUp.enrollTitle") : t("stepUp.title");
  const description = enrolling
    ? t("stepUp.enrollHint")
    : reauthenticating
      ? t("stepUp.reauthHint")
      : t("stepUp.subtitle");

  return (
    <Modal
      title={title}
      description={description}
      onClose={() => {
        if (!busy) {
          onResolved(false);
        }
      }}
      footer={
        <>
          <Button variant="quiet" onClick={() => onResolved(false)} disabled={busy}>
            {t("common.cancel")}
          </Button>
          {enrolling ? (
            <Button
              onClick={confirmEnrollment}
              busy={busy}
              disabled={code.trim().length < 6}
            >
              {busy ? t("common.saving") : t("stepUp.bind")}
            </Button>
          ) : reauthenticating ? (
            <Button
              onClick={reauthAndConfirm}
              busy={busy}
              disabled={
                reauthMethods.length === 0
                || (reauthMethod === "pwd"
                  ? !reauthPassword
                  : reauthMethod === "otp"
                    ? reauthCode.trim().length < 6
                    : reauthMethod === "recovery"
                      ? reauthCode.replace(/[\s-]/g, "").length < 10
                      : false)
              }
            >
              {busy ? t("stepUp.verifying") : t("stepUp.reauthContinue")}
            </Button>
          ) : (
            <Button
              onClick={verify}
              busy={busy}
              disabled={
                availableMethods.length === 0
                || (method === "pwd"
                  ? !password
                  : method === "otp"
                    ? code.trim().length < 6
                    : method === "recovery"
                      ? code.replace(/[\s-]/g, "").length < 10
                      : false)
              }
            >
              {busy ? t("stepUp.verifying") : t("stepUp.continue")}
            </Button>
          )}
        </>
      }
    >
      {error ? (
        <p className="f-notice f-notice--danger" role="alert" style={{ marginBlockEnd: "var(--c-space-4)" }}>
          {error}
        </p>
      ) : null}

      {phase === "verify" && requirement.windowSeconds ? (
        <p className="f-field__hint" style={{ marginBlockEnd: "var(--c-space-3)" }}>
          {t("stepUp.window", {
            minutes: Math.max(1, Math.ceil(requirement.windowSeconds / 60)),
          })}
        </p>
      ) : null}

      {enrolling ? (
        <StepUpEnrollmentForm enrollment={enrollment} code={code} onCode={setCode} />
      ) : null}

      {reauthenticating ? (
        <StepUpVerifyForm
          methods={reauthMethods}
          method={reauthMethod}
          onMethod={setReauthMethod}
          password={reauthPassword}
          onPassword={setReauthPassword}
          code={reauthCode}
          onCode={setReauthCode}
          noMethods={reauthMethods.length === 0 && methods.isSuccess}
        />
      ) : null}

      {phase === "verify"
      && !allowPasskey
      && availableMethods.length === 0
      && methods.isSuccess ? (
        <p className="f-notice" role="status">{t("stepUp.passkeyOnlyHint")}</p>
      ) : null}

      {phase === "verify" ? (
        <StepUpVerifyForm
          methods={availableMethods}
          method={method}
          onMethod={setMethod}
          password={password}
          onPassword={setPassword}
          code={code}
          onCode={setCode}
          noMethods={availableMethods.length === 0 && methods.isSuccess}
        />
      ) : null}
    </Modal>
  );
}
