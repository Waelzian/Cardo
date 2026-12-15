import type { StepUpRequirement } from "@/shared/api";
import {
  StepUpEnrollmentForm,
  StepUpVerifyForm,
} from "@/shared/components/stepup/StepUpForms";
import { useStepUpFlow } from "@/shared/components/stepup/useStepUpFlow";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  requirement: StepUpRequirement;
  /** 面板与 IdP 不同 origin，WebAuthn 断言只能由门户完成。 */
  allowPasskey?: boolean;
  /** IdP 对外 origin；允许面板跳转到门户 /step-up 完成验证或绑定。 */
  identityCenterUrl?: string;
  onResolved: (verified: boolean) => void;
};

export function StepUpDialog({
  requirement,
  allowPasskey = true,
  identityCenterUrl,
  onResolved,
}: Props) {
  const { t } = useI18n();
  const stepUpHref = identityCenterUrl
    ? `${identityCenterUrl.replace(/\/$/, "")}/step-up?returnUrl=${
      encodeURIComponent(window.location.href)
    }${requirement.error ? `&reason=${encodeURIComponent(requirement.error)}` : ""}`
    : null;
  const {
    phase,
    password,
    setPassword,
    code,
    setCode,
    reauthPassword,
    setReauthPassword,
    reauthCode,
    setReauthCode,
    busy,
    error,
    enrollment,
    methods,
    availableMethods,
    method,
    setMethod,
    reauthMethods,
    reauthMethod,
    setReauthMethod,
    verify,
    confirmEnrollment,
    reauthAndConfirm,
  } = useStepUpFlow({ requirement, allowPasskey, onResolved });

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

      {!allowPasskey && stepUpHref ? (
        <p className="f-field__hint" style={{ marginBlockEnd: "var(--c-space-3)" }} role="status">
          {t("stepUp.openIdentityCenterHint")}{" "}
          <a href={stepUpHref}>{t("stepUp.openIdentityCenter")}</a>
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
