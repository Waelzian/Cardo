import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/portal/api";
import type { AccountSecurity } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { OtpSetup } from "@/shared/components/ui/OtpSetup";
import { RecoveryCodesPanel } from "@/shared/components/ui/RecoveryCodes";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./AccountWorkspace.css";

type Props = {
  security: AccountSecurity;
  onChanged: () => void;
};

export function TotpCard({ security, onChanged }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const bound = security.totpBound;
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [confirmRemove, setConfirmRemove] = useState(false);

  const begin = useMutation({
    mutationFn: () => accountApi.beginTotp(),
    onSuccess: (result) => {
      setEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
      setError(null);
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const confirm = useMutation({
    mutationFn: () => accountApi.confirmTotp(code.trim()),
    onSuccess: (result) => {
      notify("success", t("account.totpBoundSuccess"));
      setEnrollment(null);
      setCode("");
      setRecoveryCodes(result.recoveryCodes.length > 0 ? result.recoveryCodes : null);
      onChanged();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: () => accountApi.removeTotp(),
    onSuccess: () => {
      notify("success", t("account.totpRemoved"));
      // 删除因子会撤销当前会话，强制重新登录。
      window.location.assign("/login?reauth=1");
    },
    onError: (err) => {
      setConfirmRemove(false);
      notify("error", errorMessage(err));
    },
  });

  return (
    <section className="f-workspace-section">
      <header className="account-section-head">
        <div>
          <h2>{t("account.totp")}</h2>
          <p>{t("account.mfaSubtitle")}</p>
        </div>
        <StatusBadge tone={bound ? "success" : "neutral"}>
          {bound
            ? t(security.totpEnabled ? "account.totpBound" : "account.totpDisabledBound")
            : t("account.totpNotBound")}
        </StatusBadge>
      </header>

      <div className="account-section-body">
        {recoveryCodes ? (
          <div className="f-stack">
            <RecoveryCodesPanel codes={recoveryCodes} hint={t("account.recoveryCodesOnce")} />
            <div className="account-actions">
              <Button size="small" onClick={() => setRecoveryCodes(null)}>
                {t("recoveryCodes.saved")}
              </Button>
            </div>
          </div>
        ) : null}

        {bound ? (
          <div className="account-actions">
            <span className="account-inline-status">{t("account.mfaRequired")}</span>
            <Button size="small" variant="quiet" onClick={() => setConfirmRemove(true)}>
              {t("account.removeTotp")}
            </Button>
          </div>
        ) : enrollment ? (
          <div className="f-stack">
            <OtpSetup secret={enrollment.secret} otpAuthUri={enrollment.otpAuthUri} />
            <FormField id="totp-confirm" label={t("auth.code")}>
              <Input
                className="f-task-code"
                value={code}
                onChange={(event) => setCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
                inputMode="numeric"
                autoComplete="one-time-code"
                maxLength={6}
              />
            </FormField>
            {error ? <p className="f-form-error" role="alert">{error}</p> : null}
            <div className="account-actions">
              <Button
                busy={confirm.isPending}
                disabled={code.trim().length < 6}
                onClick={() => confirm.mutate()}
              >
                {t("account.confirmTotp")}
              </Button>
              <Button
                variant="quiet"
                onClick={() => {
                  setEnrollment(null);
                  setCode("");
                  setError(null);
                }}
              >
                {t("common.cancel")}
              </Button>
            </div>
          </div>
        ) : (
          <div className="account-actions">
            <span className="account-inline-status">{t("account.totpHint")}</span>
            <Button
              size="small"
              busy={begin.isPending}
              disabled={!security.totpEnabled}
              onClick={() => begin.mutate()}
            >
              {t("account.bindTotp")}
            </Button>
            {error ? <span className="f-field__error" role="alert">{error}</span> : null}
          </div>
        )}
      </div>

      {confirmRemove ? (
        <ConfirmDialog
          title={t("account.removeTotpConfirm")}
          message={t("account.totp")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate()}
          onClose={() => setConfirmRemove(false)}
        />
      ) : null}
    </section>
  );
}
