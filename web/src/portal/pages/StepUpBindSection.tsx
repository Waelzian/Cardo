import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, ApiError, errorMessage } from "@/portal/api";
import type { AccountSecurity } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { OtpSetup } from "@/shared/components/ui/OtpSetup";
import { RecoveryCodesPanel } from "@/shared/components/ui/RecoveryCodes";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  createPasskey,
  describePasskeyError,
  isPasskeySupported,
} from "@/shared/lib/webauthn";

type StepUpBindSectionProps = {
  security: AccountSecurity | undefined;
  onStatus: (message: string) => void;
  onError: (message: string | null) => void;
  onBound: () => void;
};

/** 身份中心 /step-up 页面中的 MFA 因子绑定区块。 */
export function StepUpBindSection({
  security,
  onStatus,
  onError,
  onBound,
}: StepUpBindSectionProps) {
  const { t } = useI18n();
  const [totpEnrollment, setTotpEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [totpCode, setTotpCode] = useState("");
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [passkeyBusy, setPasskeyBusy] = useState(false);

  const beginTotp = useMutation({
    mutationFn: accountApi.beginTotp,
    onSuccess: (result) => {
      setTotpEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
      setTotpCode("");
      onError(null);
    },
    onError: (err) => onError(errorMessage(err)),
  });

  const confirmTotp = useMutation({
    mutationFn: () => accountApi.confirmTotp(totpCode.trim()),
    onSuccess: (result) => {
      setTotpEnrollment(null);
      setTotpCode("");
      setRecoveryCodes(result.recoveryCodes.length > 0 ? result.recoveryCodes : null);
      onStatus(t("account.totpBoundSuccess"));
      onBound();
    },
    onError: (err) => onError(errorMessage(err)),
  });

  async function addPasskey() {
    setPasskeyBusy(true);
    onError(null);
    try {
      const begin = await accountApi.beginPasskey(null);
      const attestation = await createPasskey(begin.options);
      const result = await accountApi.completePasskey(begin.ceremonyId, attestation, null);
      setRecoveryCodes(result.recoveryCodes.length > 0 ? result.recoveryCodes : null);
      onStatus(t("account.passkeyCreated"));
      onBound();
    } catch (err) {
      onError(err instanceof ApiError ? errorMessage(err) : describePasskeyError(err));
    } finally {
      setPasskeyBusy(false);
    }
  }

  const canBindPasskey = security?.passkeyEnabled === true
    && security.passkeySatisfiesMfa
    && isPasskeySupported();

  return (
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
  );
}
