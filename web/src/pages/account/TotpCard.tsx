import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/api";
import type { AccountSecurity } from "@/api/types";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { OtpSetup } from "@/components/ui/OtpSetup";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

type Props = {
  security: AccountSecurity;
  onChanged: () => void;
};

export function TotpCard({ security, onChanged }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const bound = security.mfaMethods.includes("totp");
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);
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
    onSuccess: () => {
      notify("success", t("account.totpBoundSuccess"));
      setEnrollment(null);
      setCode("");
      onChanged();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: () => accountApi.removeTotp(),
    onSuccess: () => {
      notify("success", t("account.totpRemoved"));
      setConfirmRemove(false);
      onChanged();
    },
    onError: (err) => {
      setConfirmRemove(false);
      notify("error", errorMessage(err));
    },
  });

  return (
    <section className="section">
      <header className="section-head">
        <div>
          <h2>{t("account.totp")}</h2>
          <p>{t("account.mfaSubtitle")}</p>
        </div>
        <span className={`status status--${bound ? "active" : "disabled"}`}>
          <i aria-hidden="true" />
          {bound ? t("account.totpBound") : t("account.totpNotBound")}
        </span>
      </header>
      <div className="section-body">
        {bound ? (
          <div className="row row--between">
            <span className="muted">{t("account.mfaRequired")}</span>
            <button
              type="button"
              className="btn btn-small btn-quiet"
              onClick={() => setConfirmRemove(true)}
            >
              {t("account.removeTotp")}
            </button>
          </div>
        ) : enrollment ? (
          <div className="stack">
            <OtpSetup secret={enrollment.secret} otpAuthUri={enrollment.otpAuthUri} />
            <div className="field-group">
              <label htmlFor="totp-confirm">{t("auth.code")}</label>
              <div className="field">
                <input
                  id="totp-confirm"
                  value={code}
                  onChange={(event) => setCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
                  inputMode="numeric"
                  maxLength={6}
                />
              </div>
            </div>
            {error ? <div className="notice notice--error">{error}</div> : null}
            <div className="row">
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => confirm.mutate()}
                disabled={confirm.isPending || code.trim().length < 6}
              >
                {confirm.isPending ? t("common.saving") : t("account.confirmTotp")}
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  setEnrollment(null);
                  setCode("");
                  setError(null);
                }}
              >
                {t("common.cancel")}
              </button>
            </div>
          </div>
        ) : (
          <div className="row row--between">
            <span className="muted">{t("account.totpHint")}</span>
            <button
              type="button"
              className="btn btn-small"
              onClick={() => begin.mutate()}
              disabled={begin.isPending || !security.totpEnabled}
            >
              {begin.isPending ? t("common.loading") : t("account.bindTotp")}
            </button>
            {error ? <span className="field-error">{error}</span> : null}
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
