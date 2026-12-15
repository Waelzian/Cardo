import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { ApiError, authApi, errorMessage } from "@/portal/api";
import type { LoginResponse } from "@/shared/api/types";
import { useSession } from "@/portal/hooks/session";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { createPasskey, describePasskeyError, getPasskeyAssertion } from "@/shared/lib/webauthn";
import { safeReturnUrl } from "@/shared/lib/returnUrl";
import type { LoginEnrollmentMethod } from "./LoginEnrollmentForm";
import { isMfaMethod, type LoginMfaMethod } from "./LoginMfaForm";

export type LoginMode = "password" | "mfa" | "enroll";

/** 登录状态机：密码 → 第二因素/绑定 → 恢复码一次性展示 → 跳转。 */
export function useLoginFlow() {
  const { t } = useI18n();
  const { user, setUser } = useSession();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const returnUrl = safeReturnUrl(params.get("returnUrl"));
  const switching = params.get("switch") === "1";
  const reauth = params.get("reauth") === "1";

  const [mode, setMode] = useState<LoginMode>("password");
  const [userName, setUserName] = useState(params.get("login_hint")?.trim() ?? "");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [challengeId, setChallengeId] = useState<string | null>(null);
  const [methods, setMethods] = useState<string[]>([]);
  const [mfaMethod, setMfaMethod] = useState<LoginMfaMethod>("totp");
  const [enrollMethod, setEnrollMethod] = useState<LoginEnrollmentMethod>("totp");
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(() => {
    const callbackError = params.get("error");
    if (callbackError === "idp_unavailable") return t("auth.idpUnavailable");
    if (callbackError === "idp_login_failed") return t("auth.idpLoginFailed");
    return null;
  });

  const registration = useQuery({
    queryKey: ["registration-status"],
    queryFn: authApi.registrationStatus,
    retry: false,
    staleTime: 60_000,
  });

  function navigateAfterLogin() {
    if (returnUrl) {
      window.location.assign(returnUrl);
      return;
    }

    navigate("/account/profile", { replace: true });
  }

  function finish(response: LoginResponse) {
    if (response.user) {
      setUser(response.user);
    }

    if (response.recoveryCodes && response.recoveryCodes.length > 0) {
      setRecoveryCodes(response.recoveryCodes);
      return;
    }

    navigateAfterLogin();
  }

  async function enterMfa(response: LoginResponse) {
    if (response.status === "mfa_required" && response.challengeId) {
      const allowed = (response.allowedMethods ?? ["totp"]).filter(isMfaMethod);
      setMethods(allowed);
      setMfaMethod(allowed[0] ?? "totp");
      setChallengeId(response.challengeId);
      setMode("mfa");
      setCode("");
      return;
    }

    if (response.status === "mfa_enrollment_required" && response.challengeId) {
      const allowed = response.allowedMethods ?? ["totp"];
      setMethods(allowed);
      setChallengeId(response.challengeId);
      setMode("enroll");
      setCode("");

      if (allowed.includes("totp")) {
        setEnrollMethod("totp");
        const result = await authApi.beginLoginTotpEnrollment(response.challengeId);
        setEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
      } else {
        setEnrollMethod("passkey");
        setEnrollment(null);
      }

      return;
    }

    finish(response);
  }

  async function submitPassword() {
    if (!userName.trim() || !password) {
      return;
    }

    setBusy(true);
    setError(null);
    try {
      await enterMfa(await authApi.login(userName.trim(), password));
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  }

  async function submitCode() {
    if (!challengeId) {
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const result =
        mode === "enroll"
          ? await authApi.completeLoginTotpEnrollment(challengeId, code.trim())
          : await authApi.verifyTotp(challengeId, code.trim());
      finish(result);
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  }

  async function submitRecovery() {
    if (!challengeId) {
      return;
    }

    setBusy(true);
    setError(null);
    try {
      finish(await authApi.verifyRecovery(challengeId, code.trim()));
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  }

  async function loginWithPasskey() {
    setBusy(true);
    setError(null);
    try {
      const begin = await authApi.passkeyLoginBegin(userName.trim() || null);
      const assertion = await getPasskeyAssertion(begin.options);
      await enterMfa(await authApi.passkeyLoginComplete(begin.ceremonyId, assertion));
    } catch (err) {
      setError(err instanceof ApiError ? errorText(err) : describePasskeyError(err));
    } finally {
      setBusy(false);
    }
  }

  async function verifyWithPasskey() {
    if (!challengeId) {
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const begin = await authApi.mfaPasskeyBegin(challengeId);
      const assertion = await getPasskeyAssertion(begin.options);
      finish(await authApi.mfaPasskeyComplete(challengeId, begin.ceremonyId, assertion));
    } catch (err) {
      setError(err instanceof ApiError ? errorText(err) : describePasskeyError(err));
    } finally {
      setBusy(false);
    }
  }

  async function enrollPasskey() {
    if (!challengeId) {
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const begin = await authApi.beginLoginPasskeyEnrollment(challengeId, null);
      const attestation = await createPasskey(begin.options);
      finish(await authApi.completeLoginPasskeyEnrollment(challengeId, begin.ceremonyId, attestation, null));
    } catch (err) {
      setError(err instanceof ApiError ? errorText(err) : describePasskeyError(err));
    } finally {
      setBusy(false);
    }
  }

  function acknowledgeRecoveryCodes() {
    setRecoveryCodes(null);
    navigateAfterLogin();
  }

  function backToPassword() {
    setMode("password");
    setChallengeId(null);
    setCode("");
    setMethods([]);
    setEnrollment(null);
    setError(null);
  }

  function errorText(err: unknown): string {
    if (err instanceof ApiError) {
      switch (err.code) {
        case "invalid_credentials":
          return t("auth.invalidCredentials");
        case "account_disabled":
          return t("auth.accountDisabled");
        case "email_not_verified":
          return t("auth.emailNotVerified");
        case "mfa_unavailable":
          return t("auth.mfaUnavailable");
        case "mfa_locked":
          return t("auth.mfaLocked");
        case "challenge_expired":
          return t("auth.loginExpired");
        case "locked_out":
          return t("auth.lockedOut");
        default:
          return errorMessage(err);
      }
    }

    return errorMessage(err);
  }

  const isPassword = mode === "password";
  const passkeyStep =
    (mode === "mfa" && mfaMethod === "passkey") || (mode === "enroll" && enrollMethod === "passkey");
  const requiredLength = mode === "mfa" && mfaMethod === "recovery" ? 10 : 6;
  const codeReady = code.replace(/[\s-]/g, "").length >= requiredLength;
  const submitDisabled = busy || (isPassword
    ? !userName.trim() || !password
    : passkeyStep || !challengeId || !codeReady);

  return {
    user,
    returnUrl,
    switching,
    reauth,
    registration,
    mode,
    isPassword,
    userName,
    setUserName,
    password,
    setPassword,
    code,
    setCode,
    methods,
    mfaMethod,
    setMfaMethod,
    enrollMethod,
    setEnrollMethod,
    enrollment,
    recoveryCodes,
    busy,
    error,
    submitDisabled,
    submitCode,
    submitRecovery,
    submitPassword,
    loginWithPasskey,
    verifyWithPasskey,
    enrollPasskey,
    acknowledgeRecoveryCodes,
    backToPassword,
  };
}
