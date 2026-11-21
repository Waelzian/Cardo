import { useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useState } from "react";
import { accountApi, errorMessage, type StepUpRequirement } from "@/api";
import {
  StepUpEnrollmentForm,
  StepUpVerifyForm,
  type StepUpMethod,
} from "@/components/portal/StepUpForms";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { describePasskeyError, getPasskeyAssertion, isPasskeySupported } from "@/lib/webauthn";

type Phase = "verify" | "enroll" | "afterEnroll";

type Props = {
  requirement: StepUpRequirement;
  onResolved: (verified: boolean) => void;
};

export function StepUpDialog({ requirement, onResolved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [phase, setPhase] = useState<Phase>(
    requirement.error === "mfa_enrollment_required" ? "enroll" : "verify",
  );
  const [method, setMethod] = useState<StepUpMethod>("pwd");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);

  const methods = useQuery({
    queryKey: ["step-up-methods"],
    queryFn: accountApi.stepUpMethods,
    enabled: phase === "verify",
    retry: false,
    staleTime: 0,
  });

  const required = requirement.required;

  const availableMethods = useMemo(() => {
    if (!methods.data) {
      return [] as StepUpMethod[];
    }

    const list: StepUpMethod[] = [];

    // reauth proves knowledge/possession (password or passkey); MFA proves a
    // second factor (TOTP or passkey). Passkeys satisfy both levels.
    if (required !== "mfa" && methods.data.password) {
      list.push("pwd");
    }

    if (required !== "reauth" && methods.data.totp) {
      list.push("otp");
    }

    if (methods.data.passkey && isPasskeySupported()) {
      list.push("fido");
    }

    return list;
  }, [methods.data, required]);

  useEffect(() => {
    if (availableMethods.length === 0 || availableMethods.includes(method)) {
      return;
    }

    setMethod(availableMethods[0]);
  }, [availableMethods, method]);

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

  async function verify() {
    setBusy(true);
    setError(null);

    try {
      if (method === "pwd") {
        await accountApi.stepUp({ method: "pwd", password });
      } else if (method === "otp") {
        await accountApi.stepUp({ method: "otp", code: code.trim() });
      } else {
        const begin = await accountApi.beginStepUpPasskey();
        const assertion = await getPasskeyAssertion(begin.options);
        await accountApi.stepUp({ method: "fido", ceremonyId: begin.ceremonyId, assertion });
      }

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

  async function confirmEnrollment() {
    setBusy(true);
    setError(null);

    try {
      await accountApi.confirmTotp(code.trim());
      notify("success", t("account.totpBoundSuccess"));
      setCode("");
      setMethod("otp");
      setPhase("afterEnroll");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  const enrolling = phase === "enroll";
  const title = enrolling ? t("stepUp.enrollTitle") : t("stepUp.title");
  const description = enrolling ? t("stepUp.enrollHint") : t("stepUp.subtitle");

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
          <button type="button" className="btn" onClick={() => onResolved(false)} disabled={busy}>
            {t("common.cancel")}
          </button>
          {enrolling ? (
            <button
              type="button"
              className="btn btn-primary"
              onClick={confirmEnrollment}
              disabled={busy || code.trim().length < 6}
            >
              {busy ? t("common.saving") : t("stepUp.bind")}
            </button>
          ) : (
            <button
              type="button"
              className="btn btn-primary"
              onClick={verify}
              disabled={
                busy
                || (phase === "verify" && availableMethods.length === 0)
                || (method === "pwd"
                  ? !password
                  : method === "otp"
                    ? code.trim().length < 6
                    : false)
              }
            >
              {busy ? t("stepUp.verifying") : t("stepUp.continue")}
            </button>
          )}
        </>
      }
    >
      {error ? (
        <div className="notice notice--error" role="alert" style={{ marginBottom: 14 }}>
          {error}
        </div>
      ) : null}

      {phase === "verify" && requirement.windowSeconds ? (
        <p className="muted" style={{ margin: "0 0 12px", fontSize: 10.5 }}>
          {t("stepUp.window", {
            minutes: Math.max(1, Math.ceil(requirement.windowSeconds / 60)),
          })}
        </p>
      ) : null}

      {phase === "enroll" || phase === "afterEnroll" ? (
        <StepUpEnrollmentForm
          enrollment={enrollment}
          code={code}
          onCode={setCode}
          afterEnroll={phase === "afterEnroll"}
        />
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
