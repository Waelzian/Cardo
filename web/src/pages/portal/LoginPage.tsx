import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router-dom";
import { ApiError, authApi, errorMessage } from "@/api";
import type { LoginResponse } from "@/api/types";
import { PortalShell } from "@/components/portal/PortalShell";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { homePathFor } from "@/lib/permissions";
import { describePasskeyError, getPasskeyAssertion } from "@/lib/webauthn";
import { LoginCodeForm, LoginEnrollForm, LoginPasswordForm } from "./LoginForms";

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

  function enterMfa(response: LoginResponse) {
    if (response.status === "mfa_required" && response.challengeId) {
      setChallengeId(response.challengeId);
      setMode("mfa");
      return;
    }

    if (response.status === "mfa_enrollment_required" && response.challengeId) {
      setChallengeId(response.challengeId);
      void beginEnrollment(response.challengeId);
      return;
    }

    finish(response);
  }

  async function beginEnrollment(id: string) {
    setBusy(true);
    setError(null);
    try {
      const result = await authApi.beginLoginTotpEnrollment(id);
      setEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
      setMode("enroll");
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  }

  async function submitPassword() {
    if (!userName.trim() || !password) {
      return;
    }

    setBusy(true);
    setError(null);
    try {
      enterMfa(await authApi.login(userName.trim(), password));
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
      enterMfa(await authApi.passkeyLoginComplete(begin.ceremonyId, assertion));
    } catch (err) {
      setError(err instanceof ApiError ? errorText(err) : describePasskeyError(err));
    } finally {
      setBusy(false);
    }
  }

  const title =
    mode === "password"
      ? t("auth.loginTitle")
      : mode === "mfa"
        ? t("auth.mfaTitle")
        : t("auth.enrollTitle");
  const subtitle =
    mode === "password"
      ? t("auth.loginSubtitle")
      : mode === "mfa"
        ? t("auth.mfaSubtitle")
        : t("auth.enrollSubtitle");

  return (
    <PortalShell
      title={title}
      subtitle={subtitle}
      footer={
        mode === "password" && registration.data?.enabled ? (
          <>
            <span>{t("auth.registerSubtitle")}</span>
            <Link className="link-button" to="/register">
              {t("auth.registerLink")}
            </Link>
          </>
        ) : (
          <span>{t("app.tagline")}</span>
        )
      }
    >
      {reauth || switching ? (
        <div className="notice" style={{ marginBottom: 14 }}>
          {reauth ? t("auth.loginExpired") : t("auth.switching")}
        </div>
      ) : null}

      {error ? (
        <div className="notice notice--error" role="alert" style={{ marginBottom: 14 }}>
          {error}
        </div>
      ) : null}

      {mode === "password" ? (
        <LoginPasswordForm
          userName={userName}
          password={password}
          busy={busy}
          onUserName={setUserName}
          onPassword={setPassword}
          onSubmit={() => void submitPassword()}
          onPasskey={() => void loginWithPasskey()}
        />
      ) : null}

      {mode === "mfa" ? (
        <LoginCodeForm
          code={code}
          busy={busy}
          onCode={setCode}
          onSubmit={() => void submitCode()}
          onBack={() => {
            setMode("password");
            setChallengeId(null);
            setCode("");
            setError(null);
          }}
        />
      ) : null}

      {mode === "enroll" && enrollment ? (
        <LoginEnrollForm
          enrollment={enrollment}
          code={code}
          busy={busy}
          onCode={setCode}
          onSubmit={() => void submitCode()}
        />
      ) : null}

      {mode === "enroll" && !enrollment && busy ? (
        <div className="loading-block">
          <span className="spinner" aria-hidden="true" />
          {t("common.loading")}
        </div>
      ) : null}
    </PortalShell>
  );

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
