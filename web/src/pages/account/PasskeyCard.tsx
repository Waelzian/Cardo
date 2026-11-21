import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/api";
import type { AccountSecurity, PasskeyInfo } from "@/api/types";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { createPasskey, describePasskeyError, isPasskeySupported } from "@/lib/webauthn";

type Props = {
  security: AccountSecurity;
  onChanged: () => void;
};

export function PasskeyCard({ security, onChanged }: Props) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [removeTarget, setRemoveTarget] = useState<PasskeyInfo | null>(null);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editingName, setEditingName] = useState("");

  const remove = useMutation({
    mutationFn: (id: string) => accountApi.deletePasskey(id),
    onSuccess: () => {
      notify("success", t("account.passkeyRemoved"));
      setRemoveTarget(null);
      onChanged();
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
      await accountApi.completePasskey(begin.ceremonyId, attestation, name.trim() || null);
      notify("success", t("account.passkeyCreated"));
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
    <section className="section">
      <header className="section-head">
        <div>
          <h2>{t("account.passkeys")}</h2>
          <p>{t("account.mfaSubtitle")}</p>
        </div>
        <span className={`status status--${security.passkeys.length > 0 ? "active" : "disabled"}`}>
          <i aria-hidden="true" />
          {security.passkeys.length}
        </span>
      </header>
      <div className="section-body">
        {security.passkeys.length === 0 ? (
          <p className="muted" style={{ margin: 0 }}>{t("account.noPasskeys")}</p>
        ) : (
          <div className="leaf-list">
            {security.passkeys.map((passkey) => (
              <div className="leaf-list-item" key={passkey.id}>
                <div style={{ flex: 1 }}>
                  {editingId === passkey.id ? (
                    <div className="row">
                      <div className="field" style={{ flex: 1 }}>
                        <input
                          value={editingName}
                          onChange={(event) => setEditingName(event.target.value)}
                          autoFocus
                        />
                      </div>
                      <button
                        type="button"
                        className="btn btn-small"
                        onClick={() =>
                          rename.mutate({ id: passkey.id, value: editingName.trim() })
                        }
                        disabled={rename.isPending || !editingName.trim()}
                      >
                        {t("common.save")}
                      </button>
                      <button
                        type="button"
                        className="btn btn-small btn-quiet"
                        onClick={() => setEditingId(null)}
                      >
                        {t("common.cancel")}
                      </button>
                    </div>
                  ) : (
                    <>
                      <b>{passkey.name}</b>
                      <span>
                        {formatDateTime(passkey.createdAt, lang)}
                        {passkey.lastUsedAt
                          ? ` · ${t("common.lastUsed")} ${formatDateTime(passkey.lastUsedAt, lang)}`
                          : ""}
                      </span>
                    </>
                  )}
                </div>
                {editingId !== passkey.id ? (
                  <div className="row" style={{ flexWrap: "nowrap" }}>
                    <button
                      type="button"
                      className="btn btn-small btn-quiet"
                      onClick={() => {
                        setEditingId(passkey.id);
                        setEditingName(passkey.name);
                      }}
                    >
                      {t("common.edit")}
                    </button>
                    <button
                      type="button"
                      className="btn btn-small btn-quiet"
                      onClick={() => setRemoveTarget(passkey)}
                    >
                      {t("common.remove")}
                    </button>
                  </div>
                ) : null}
              </div>
            ))}
          </div>
        )}

        {error ? (
          <div className="notice notice--error" role="alert" style={{ marginTop: 12 }}>
            {error}
          </div>
        ) : null}

        {supported ? (
          <div className="row" style={{ marginTop: 14 }}>
            <div className="field" style={{ width: 220 }}>
              <input
                value={name}
                onChange={(event) => setName(event.target.value)}
                placeholder={t("account.passkeyName")}
              />
            </div>
            <button
              type="button"
              className="btn btn-small"
              onClick={() => void addPasskey()}
              disabled={busy}
            >
              {busy ? t("common.loading") : t("account.addPasskey")}
            </button>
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
