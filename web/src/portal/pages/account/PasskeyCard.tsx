import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/portal/api";
import type { AccountSecurity, PasskeyInfo } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { RecoveryCodesPanel } from "@/shared/components/ui/RecoveryCodes";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { createPasskey, describePasskeyError, isPasskeySupported } from "@/shared/lib/webauthn";
import "./AccountWorkspace.css";

type Props = {
  security: AccountSecurity;
  onChanged: () => void;
};

export function PasskeyCard({ security, onChanged }: Props) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState("");
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [removeTarget, setRemoveTarget] = useState<PasskeyInfo | null>(null);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editingName, setEditingName] = useState("");

  const remove = useMutation({
    mutationFn: (id: string) => accountApi.deletePasskey(id),
    onSuccess: () => {
      notify("success", t("account.passkeyRemoved"));
      // 删除因子会撤销当前会话，强制重新登录。
      window.location.assign("/login?reauth=1");
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const rename = useMutation({
    mutationFn: ({ id, value }: { id: string; value: string }) =>
      accountApi.renamePasskey(id, value),
    onSuccess: () => {
      notify("success", t("account.passkeyRenamed"));
      setEditingId(null);
      onChanged();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  async function addPasskey() {
    setBusy(true);
    setError(null);
    try {
      const begin = await accountApi.beginPasskey(name.trim() || null);
      const attestation = await createPasskey(begin.options);
      const result = await accountApi.completePasskey(begin.ceremonyId, attestation, name.trim() || null);
      notify("success", t("account.passkeyCreated"));
      setRecoveryCodes(result.recoveryCodes.length > 0 ? result.recoveryCodes : null);
      setName("");
      onChanged();
    } catch (err) {
      setError(err instanceof Error && !(err instanceof DOMException) ? errorMessage(err) : describePasskeyError(err));
    } finally {
      setBusy(false);
    }
  }

  const supported = isPasskeySupported() && security.passkeyEnabled;

  return (
    <section className="f-workspace-section">
      <header className="account-section-head">
        <div>
          <h2>{t("account.passkeys")}</h2>
          <p>{t("account.mfaSubtitle")}</p>
        </div>
        <StatusBadge tone={security.passkeys.length > 0 ? "success" : "neutral"}>
          {security.passkeys.length}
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

        {security.passkeys.length === 0 ? (
          <p className="f-muted">{t("account.noPasskeys")}</p>
        ) : (
          <ul className="account-list">
            {security.passkeys.map((passkey) => (
              <li key={passkey.id}>
                {editingId === passkey.id ? (
                  <div className="account-inline-edit">
                    <Input
                      aria-label={t("account.passkeyName")}
                      value={editingName}
                      onChange={(event) => setEditingName(event.target.value)}
                      autoFocus
                    />
                    <Button
                      size="small"
                      busy={rename.isPending}
                      disabled={!editingName.trim()}
                      onClick={() => rename.mutate({ id: passkey.id, value: editingName.trim() })}
                    >
                      {t("common.save")}
                    </Button>
                    <Button size="small" variant="quiet" onClick={() => setEditingId(null)}>
                      {t("common.cancel")}
                    </Button>
                  </div>
                ) : (
                  <>
                    <div className="account-list__record">
                      <strong>{passkey.name}</strong>
                      <small>
                        {formatDateTime(passkey.createdAt, lang)}
                        {passkey.lastUsedAt
                          ? ` · ${t("common.lastUsed")} ${formatDateTime(passkey.lastUsedAt, lang)}`
                          : ""}
                        {` · ${passkey.mfaEligible ? t("account.passkeyMfaEligible") : t("account.passkeyLoginOnly")}`}
                      </small>
                    </div>
                    <div className="account-list__actions">
                      <Button
                        size="small"
                        variant="quiet"
                        onClick={() => {
                          setEditingId(passkey.id);
                          setEditingName(passkey.name);
                        }}
                      >
                        {t("common.edit")}
                      </Button>
                      <Button size="small" variant="quiet" onClick={() => setRemoveTarget(passkey)}>
                        {t("common.remove")}
                      </Button>
                    </div>
                  </>
                )}
              </li>
            ))}
          </ul>
        )}

        {error ? <p className="f-form-error" role="alert">{error}</p> : null}

        {supported ? (
          <div className="f-inline-form">
            <FormField id="passkey-name" label={t("account.passkeyName")}>
              <Input
                value={name}
                onChange={(event) => setName(event.target.value)}
                placeholder={t("account.passkeyName")}
                maxLength={64}
              />
            </FormField>
            <Button size="small" busy={busy} onClick={() => void addPasskey()}>
              {t("account.addPasskey")}
            </Button>
          </div>
        ) : null}
      </div>

      {removeTarget ? (
        <ConfirmDialog
          title={t("account.removePasskeyConfirm")}
          message={removeTarget.name}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(removeTarget.id)}
          onClose={() => setRemoveTarget(null)}
        />
      ) : null}
    </section>
  );
}
