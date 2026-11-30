import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router-dom";
import { ApiError, authApi, errorMessage } from "@/api";
import type { LoginResponse } from "@/api/types";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/components/portal/FocusTask";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { homePathFor } from "@/lib/permissions";
import { describePasskeyError, getPasskeyAssertion, isPasskeySupported } from "@/lib/webauthn";
import { LoginCodeFields, LoginPasswordFields } from "./LoginForms";

type Mode = "password" | "mfa" | "enroll";

export function LoginPage() {
  const { t } = useI18n();
  const { user, setUser } = useSession();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const returnUrl = safeReturnUrl(params.get("returnUrl"));
  const loginHint = params.get("login_hint")?.trim() ?? "";
  const switching = params.get("switch") === "1";
  const reauth = params.get("reauth") === "1";

  const [mode, setMode] = useState<Mode>("password");
  const [userName, setUserName] = useState(loginHint);
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [challengeId, setChallengeId] = useState<string | null>(null);
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const registration = useQuery({
    queryKey: ["registration-status"],
    queryFn: authApi.registrationStatus,
    retry: false,
    staleTime: 60_000,
  });

  if (user && !returnUrl && !switching && !reauth) {
    return <Navigate to={homePathFor(user)} replace />;
  }

  function finish(response: LoginResponse) {
    if (response.user) {
      setUser(response.user);
    }

    if (returnUrl) {
      window.location.assign(returnUrl);
      return;
    }

    navigate(homePathFor(response.user), { replace: true });
  }

  async function enterMfa(response: LoginResponse) {
    if (response.status === "mfa_required" && response.challengeId) {
      setChallengeId(response.challengeId);
      setMode("mfa");
      return;
    }

    if (response.status === "mfa_enrollment_required" && response.challengeId) {
      setChallengeId(response.challengeId);
      try {
        const result = await authApi.beginLoginTotpEnrollment(response.challengeId);
        setEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
        setMode("enroll");
      } catch (err) {
        setError(errorText(err));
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
    if (!challengeId || code.trim().length < 6) {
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

  const isPassword = mode === "password";
  const authorizationRequest = returnUrl && new URL(returnUrl, window.location.origin).pathname === "/connect/authorize";
  const title = t(isPassword ? "auth.loginTitle" : mode === "mfa" ? "auth.mfaTitle" : "auth.enrollTitle");
  const subtitle = isPassword
    ? t(authorizationRequest ? "auth.authorizationLoginSubtitle" : "auth.loginSubtitle")
    : t(mode === "mfa" ? "auth.mfaSubtitle" : "auth.enrollSubtitle");
  const submitDisabled = busy || (isPassword ? !userName.trim() || !password : !challengeId || code.trim().length < 6);
  const submitLabel = isPassword
    ? t(busy ? "auth.signingIn" : "auth.signIn")
    : mode === "mfa"
      ? t(busy ? "auth.verifying" : "auth.verify")
      : t(busy ? "auth.enrollCompleting" : "auth.enrollComplete");

  return (
    <FocusPortalShell>
      <FocusTask
        title={title}
        description={subtitle}
        inlineActions
        onSubmit={(event) => {
          event.preventDefault();
          if (!submitDisabled) void (isPassword ? submitPassword() : submitCode());
        }}
        actions={(
          <>
            <FocusSubmit disabled={submitDisabled}>{submitLabel}</FocusSubmit>
            {isPassword && isPasskeySupported() ? (
              <button type="button" className="f-task-quiet" onClick={() => void loginWithPasskey()} disabled={busy}>
                {t("auth.usePasskey")}
              </button>
            ) : null}
            {isPassword && registration.data?.enabled ? (
              <div className="f-task-register">
                <Link className="f-task-quiet" to="/register">{t("auth.registerLink")}</Link>
                <p className="f-task-note f-task-note--small">{t("auth.registerSubtitle")}</p>
              </div>
            ) : null}
            {mode === "mfa" ? (
              <button type="button" className="f-task-quiet" onClick={backToPassword}>
                {t("auth.backToPassword")}
              </button>
            ) : null}
          </>
        )}
      >
        {reauth || switching ? <p className="f-task-note">{t(reauth ? "auth.loginExpired" : "auth.switching")}</p> : null}
        {error ? <p className="f-task-alert" role="alert">{error}</p> : null}
        {isPassword ? (
          <LoginPasswordFields userName={userName} password={password} onUserName={setUserName} onPassword={setPassword} />
        ) : (
          <LoginCodeFields code={code} onCode={setCode} enrollment={mode === "enroll" ? enrollment : null} />
        )}
      </FocusTask>
    </FocusPortalShell>
  );

  function backToPassword() {
    setMode("password");
    setChallengeId(null);
    setCode("");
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
        case "locked_out":
          return t("auth.lockedOut");
        default:
          return errorMessage(err);
      }
    }

    return errorMessage(err);
  }
}

/** Only same-origin paths are allowed as a post-login target. */
export function safeReturnUrl(value: string | null): string | null {
  if (!value || !value.startsWith("/") || value.startsWith("//") || value.startsWith("/\\")) {
    return null;
  }

  if (/[\u0000-\u001F\u007F]/.test(value)) {
    return null;
  }

  try {
    const url = new URL(value, window.location.origin);
    if (url.origin !== window.location.origin) {
      return null;
    }

    if (url.pathname.startsWith("//") || url.pathname.startsWith("/\\")) {
      return null;
    }

    return url.pathname + url.search + url.hash;
  } catch {
    return null;
  }
}
