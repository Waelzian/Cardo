import { useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { accountApi, ApiError, errorMessage } from "@/portal/api";
import { FocusPortalShell } from "@/shared/components/focus/FocusTask";
import type { StepUpMethod } from "@/shared/components/stepup/StepUpForms";
import { Button } from "@/shared/components/ui/Button";
import { ListSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { OtpSetup } from "@/shared/components/ui/OtpSetup";
import { RecoveryCodesPanel } from "@/shared/components/ui/RecoveryCodes";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  createPasskey,
  describePasskeyError,
  getPasskeyAssertion,
  isPasskeySupported,
} from "@/shared/lib/webauthn";
import "./account/AccountWorkspace.css";

/** 身份中心 /step-up：面板跨 origin 无法完成 Passkey 或绑定时，在此完成验证后回跳。 */
export function StepUpPage() {
  const { t } = useI18n();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const rawReturn = params.get("returnUrl");
  const reason = params.get("reason");

  const methodsQuery = useQuery({
    queryKey: ["step-up-methods"],
    queryFn: accountApi.stepUpMethods,
    retry: false,
    staleTime: 0,
  });
  const securityQuery = useQuery({
    queryKey: ["account-security"],
    queryFn: accountApi.security,
    retry: false,
  });
  const originsQuery = useQuery({
    queryKey: ["step-up-return-origins"],
    queryFn: accountApi.stepUpReturnOrigins,
    retry: false,
  });

  const availableMethods = useMemo<StepUpMethod[]>(() => {
    const data = methodsQuery.data;
    if (!data) {
      return [];
    }

    const list: StepUpMethod[] = [];
    if (data.password) list.push("pwd");
    if (data.totp) list.push("otp");
    if (data.passkey && isPasskeySupported()) list.push("fido");
    if (data.recovery) list.push("recovery");
    return list;
  }, [methodsQuery.data]);

  const [method, setMethod] = useState<StepUpMethod>("pwd");
  useEffect(() => {
    if (availableMethods.length === 0 || availableMethods.includes(method)) {
      return;
    }

    setMethod(availableMethods[0]);
  }, [availableMethods, method]);

  const returnValidation = useMemo(() => {
    if (!rawReturn) {
      return { kind: "none" as const };
    }

    try {
      const url = new URL(rawReturn);
      const allowed = originsQuery.data?.origins ?? [];
      if ((url.protocol === "http:" || url.protocol === "https:") && allowed.includes(url.origin)) {
        return { kind: "allowed" as const, href: url.toString() };
      }
    } catch {
      // 非法 URL 按不允许处理。
    }

    return { kind: "invalid" as const };
  }, [originsQuery.data, rawReturn]);

  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<string | null>(null);

  const [totpEnrollment, setTotpEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [totpCode, setTotpCode] = useState("");
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [passkeyBusy, setPasskeyBusy] = useState(false);

  function completeVerification() {
    setStatus(t("stepUpPortal.verified"));
    if (returnValidation.kind === "allowed") {
      window.location.assign(returnValidation.href);
      return;
    }

    navigate("/account/security", { replace: true });
  }

  async function verify() {
    setBusy(true);
    setError(null);
    try {
      if (method === "pwd") {
        await accountApi.stepUp({ method: "pwd", password });
      } else if (method === "otp") {
        await accountApi.stepUp({ method: "otp", code: code.trim() });
      } else if (method === "recovery") {
        await accountApi.stepUp({ method: "recovery", code: code.trim() });
      } else {
        const begin = await accountApi.beginStepUpPasskey();
        const assertion = await getPasskeyAssertion(begin.options);
        await accountApi.stepUp({ method: "fido", ceremonyId: begin.ceremonyId, assertion });
      }

      completeVerification();
    } catch (err) {
      setError(
        err instanceof ApiError
          ? errorMessage(err)
          : err instanceof DOMException || method === "fido"
            ? describePasskeyError(err)
            : errorMessage(err),
      );
    } finally {
      setBusy(false);
    }
  }

  const beginTotp = useMutation({
    mutationFn: accountApi.beginTotp,
    onSuccess: (result) => {
      setTotpEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
      setTotpCode("");
      setError(null);
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const confirmTotp = useMutation({
    mutationFn: () => accountApi.confirmTotp(totpCode.trim()),
    onSuccess: (result) => {
      setTotpEnrollment(null);
      setTotpCode("");
      setRecoveryCodes(result.recoveryCodes.length > 0 ? result.recoveryCodes : null);
      setStatus(t("account.totpBoundSuccess"));
      void methodsQuery.refetch();
      void securityQuery.refetch();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  async function addPasskey() {
    setPasskeyBusy(true);
    setError(null);
    try {
      const begin = await accountApi.beginPasskey(null);
      const attestation = await createPasskey(begin.options);
      const result = await accountApi.completePasskey(begin.ceremonyId, attestation, null);
      setRecoveryCodes(result.recoveryCodes.length > 0 ? result.recoveryCodes : null);
      setStatus(t("account.passkeyCreated"));
      void methodsQuery.refetch();
      void securityQuery.refetch();
    } catch (err) {
      setError(err instanceof ApiError ? errorMessage(err) : describePasskeyError(err));
    } finally {
      setPasskeyBusy(false);
    }
  }

  const security = securityQuery.data;
  const canBindPasskey = security?.passkeyEnabled === true
    && security.passkeySatisfiesMfa
    && isPasskeySupported();

  return (
    <FocusPortalShell wide>
      <div className="account-page">
        <header className="account-heading">
          <div>
            <h1>{t("stepUpPortal.title")}</h1>
            <p>{t("stepUpPortal.subtitle")}</p>
          </div>
        </header>

        {reason === "mfa_enrollment_required" ? (
          <p className="f-notice" role="status">{t("stepUp.enrollHint")}</p>
        ) : null}

        {returnValidation.kind === "invalid" ? (
          <p className="f-task-alert" role="alert">{t("stepUpPortal.invalidReturn")}</p>
        ) : null}

        {status ? <p className="f-notice" role="status">{status}</p> : null}
        {error ? <p className="f-form-error" role="alert">{error}</p> : null}

        <WorkspaceSection title={t("stepUpPortal.verifyTitle")}>
          {methodsQuery.isLoading ? (
            <ListSkeleton label={t("common.loading")} rows={2} />
          ) : availableMethods.length === 0 ? (
            <p className="f-notice" role="status">{t("stepUpPortal.noMethods")}</p>
          ) : (
            <div className="f-stack">
              {availableMethods.length > 1 ? (
                <div className="f-dialog-actions">
                  {availableMethods.map((option) => (
                    <Button
                      key={option}
                      size="small"
                      variant={method === option ? "primary" : "secondary"}
                      aria-pressed={method === option}
                      onClick={() => {
                        setMethod(option);
                        setCode("");
                      }}
                    >
                      {option === "pwd"
                        ? t("stepUp.password")
                        : option === "otp"
                          ? t("stepUp.totp")
                          : option === "fido"
                            ? t("stepUp.passkey")
                            : t("stepUp.recovery")}
                    </Button>
                  ))}
                </div>
              ) : null}

              {method === "pwd" ? (
                <FormField id="step-up-password" label={t("stepUp.password")}>
                  <Input
                    type="password"
                    value={password}
                    onChange={(event) => setPassword(event.target.value)}
                    autoComplete="current-password"
                  />
                </FormField>
              ) : null}

              {method === "otp" ? (
                <FormField id="step-up-otp" label={t("stepUp.code")}>
                  <Input
                    value={code}
                    onChange={(event) => setCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
                    inputMode="numeric"
                    autoComplete="one-time-code"
                    maxLength={6}
                  />
                </FormField>
              ) : null}

              {method === "recovery" ? (
                <FormField id="step-up-recovery" label={t("stepUp.recoveryCode")}>
                  <Input
                    value={code}
                    onChange={(event) => setCode(event.target.value.toUpperCase().slice(0, 14))}
                    autoComplete="one-time-code"
                    maxLength={14}
                  />
                </FormField>
              ) : null}

              {method === "fido" ? (
                <p className="f-notice" role="status">{t("stepUp.passkey")}</p>
              ) : null}

              <div className="account-actions">
                <Button
                  variant="primary"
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
                  onClick={() => void verify()}
                >
                  {busy ? t("stepUp.verifying") : t("stepUp.continue")}
                </Button>
              </div>
            </div>
          )}
        </WorkspaceSection>

        <WorkspaceSection title={t("stepUpPortal.bindTitle")}>
          <div className="f-stack">
            {recoveryCodes ? (
              <RecoveryCodesPanel codes={recoveryCodes} hint={t("account.recoveryCodesOnce")} />
            ) : null}

            {security?.totpEnabled ? (
              totpEnrollment ? (
                <div className="f-stack">
                  <OtpSetup secret={totpEnrollment.secret} otpAuthUri={totpEnrollment.otpAuthUri} />
                  <FormField id="step-up-bind-totp" label={t("auth.code")}>
                    <Input
                      value={totpCode}
                      onChange={(event) => setTotpCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
                      inputMode="numeric"
                      autoComplete="one-time-code"
                      maxLength={6}
                    />
                  </FormField>
                  <div className="account-actions">
                    <Button
                      busy={confirmTotp.isPending}
                      disabled={totpCode.trim().length < 6}
                      onClick={() => confirmTotp.mutate()}
                    >
                      {t("account.confirmTotp")}
                    </Button>
                    <Button
                      variant="quiet"
                      onClick={() => {
                        setTotpEnrollment(null);
                        setTotpCode("");
                      }}
                    >
                      {t("common.cancel")}
                    </Button>
                  </div>
                </div>
              ) : (
                <div className="account-actions">
                  <Button busy={beginTotp.isPending} onClick={() => beginTotp.mutate()}>
                    {t("stepUpPortal.bindTotp")}
                  </Button>
                </div>
              )
            ) : null}

            {canBindPasskey ? (
              <div className="account-actions">
                <Button busy={passkeyBusy} onClick={() => void addPasskey()}>
                  {t("stepUpPortal.bindPasskey")}
                </Button>
              </div>
            ) : security?.passkeyEnabled && !security.passkeySatisfiesMfa ? (
              <p className="f-field__hint">{t("stepUpPortal.bindPasskeyDisabled")}</p>
            ) : null}
          </div>
        </WorkspaceSection>
      </div>
    </FocusPortalShell>
  );
}
