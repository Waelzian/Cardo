import { useState } from "react";
import { accountApi, errorMessage } from "@/portal/api";
import type { AccountSecurity } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { RecoveryCodesPanel } from "@/shared/components/ui/RecoveryCodes";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./AccountWorkspace.css";

type Props = {
  security: AccountSecurity;
  onChanged: () => void;
};

/** 恢复码：显示剩余数量；重新生成需再认证，旧码立即作废。 */
export function RecoveryCodesCard({ security, onChanged }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [codes, setCodes] = useState<string[] | null>(null);
  const [confirm, setConfirm] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function regenerate() {
    setBusy(true);
    setError(null);
    try {
      const result = await accountApi.regenerateRecoveryCodes();
      setCodes(result.codes);
      setConfirm(false);
      notify("success", t("account.recoveryCodesRegenerated"));
      onChanged();
    } catch (err) {
      setConfirm(false);
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  const remaining = security.recoveryCodesRemaining;

  return (
    <section className="f-workspace-section">
      <header className="account-section-head">
        <div>
          <h2>{t("account.recoveryCodes")}</h2>
          <p>{t("account.recoveryCodesHint")}</p>
        </div>
        <StatusBadge tone={remaining > 0 ? "success" : "neutral"}>
          {t("account.recoveryCodesRemaining", { count: remaining })}
        </StatusBadge>
      </header>

      <div className="account-section-body">
        {codes ? (
          <div className="f-stack">
            <RecoveryCodesPanel codes={codes} hint={t("account.recoveryCodesOnce")} />
            <div className="account-actions">
              <Button size="small" onClick={() => setCodes(null)}>
                {t("recoveryCodes.saved")}
              </Button>
            </div>
          </div>
        ) : (
          <div className="account-actions">
            <span className="account-inline-status">
              {remaining > 0 && remaining < 3
                ? t("account.recoveryCodesLow")
                : t("account.recoveryCodesHint")}
            </span>
            <Button size="small" variant="quiet" busy={busy} onClick={() => setConfirm(true)}>
              {t("account.regenerateRecoveryCodes")}
            </Button>
            {error ? <span className="f-field__error" role="alert">{error}</span> : null}
          </div>
        )}
      </div>

      {confirm ? (
        <ConfirmDialog
          title={t("account.regenerateRecoveryCodesConfirm")}
          message={t("account.recoveryCodesHint")}
          busy={busy}
          onConfirm={() => void regenerate()}
          onClose={() => setConfirm(false)}
        />
      ) : null}
    </section>
  );
}
