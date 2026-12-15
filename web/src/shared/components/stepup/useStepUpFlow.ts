import { useEffect, useState } from "react";
import { ApiError, accountApi, errorMessage, type StepUpRequirement } from "@/shared/api";
import type { StepUpMethod } from "@/shared/components/stepup/StepUpForms";
import { useStepUpMethods } from "@/shared/components/stepup/useStepUpMethods";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { describePasskeyError, getPasskeyAssertion } from "@/shared/lib/webauthn";

type Phase = "verify" | "enroll" | "enrollReauth";

export function useStepUpFlow({
  requirement,
  allowPasskey,
  onResolved,
}: {
  requirement: StepUpRequirement;
  allowPasskey: boolean;
  onResolved: (verified: boolean) => void;
}) {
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

  function errorText(err: unknown, stepUpMethod: StepUpMethod): string {
    if (err instanceof ApiError) {
      return errorMessage(err);
    }

    if (err instanceof DOMException || stepUpMethod === "fido") {
      return describePasskeyError(err);
    }

    return errorMessage(err);
  }

  async function verify() {
    setBusy(true);
    setError(null);

    try {
      await performStepUp(method, password, code);
      onResolved(true);
    } catch (err) {
      setError(errorText(err, method));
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
      setError(errorText(err, reauthMethod));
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
      } else if (err instanceof ApiError && err.code === "reauth_required") {
        setPhase("enrollReauth");
        setError(errorMessage(err));
      } else {
        setPhase("enroll");
        setCode("");
        setError(errorMessage(err));
      }
    } finally {
      setBusy(false);
    }
  }

  return {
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
  };
}
