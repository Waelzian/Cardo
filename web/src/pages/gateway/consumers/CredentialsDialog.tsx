import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { consumersApi, errorMessage } from "@/api";
import type {
  ConsumerCredential,
  CreatedConsumerCredential,
  GatewayConsumer,
} from "@/api/types";
import { Field } from "@/components/layout/Field";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { CopyButton } from "@/components/ui/CopyButton";
import { Modal } from "@/components/ui/Modal";
import { StatusMark } from "@/components/ui/StatusMark";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function CredentialsDialog({
  consumer,
  canWrite,
  onClose,
}: {
  consumer: GatewayConsumer;
  canWrite: boolean;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [mode, setMode] = useState<"generate" | "import">("generate");
  const [name, setName] = useState("");
  const [expiresAt, setExpiresAt] = useState("");
  const [importedKey, setImportedKey] = useState("");
  const [created, setCreated] = useState<CreatedConsumerCredential | null>(null);
  const [revokeTarget, setRevokeTarget] = useState<ConsumerCredential | null>(null);

  const credentials = useQuery({
    queryKey: ["gateway-consumer-credentials", consumer.id],
    queryFn: () => consumersApi.credentials(consumer.id),
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-consumer-credentials", consumer.id] });
    queryClient.invalidateQueries({ queryKey: ["gateway-consumers"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  };

  const create = useMutation({
    mutationFn: () =>
      consumersApi.createCredential(consumer.id, {
        name: name.trim() || null,
        expiresAt: expiresAt ? new Date(expiresAt).toISOString() : null,
        key: mode === "import" ? importedKey.trim() : null,
      }),
    onSuccess: (result) => {
      setCreated(result);
      setName("");
      setExpiresAt("");
      setImportedKey("");
      notify("success", t("gateway.consumers.credentialsCreated"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const revoke = useMutation({
    mutationFn: (id: string) => consumersApi.revokeCredential(id),
    onSuccess: () => {
      setRevokeTarget(null);
      notify("success", t("gateway.consumers.credentialRevoked"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const imported = importedKey.trim();
  const importInvalid =
    mode === "import"
    && (imported.length < 32 || imported.length > 256 || /\s/.test(imported));
  const expiryInvalid = Boolean(expiresAt) && new Date(expiresAt).getTime() <= Date.now();

  return (
    <>
      <Modal
        title={t("gateway.consumers.credentialsTitle", { name: consumer.displayName })}
        wide
        onClose={onClose}
        footer={
          <button type="button" className="btn" onClick={onClose}>
            {t("common.close")}
          </button>
        }
      >
        {created ? (
          <div className="notice" role="status">
            <b>{t("gateway.consumers.plaintextOnce")}</b>
            <div className="secret-row">
              <code className="secret-value">{created.key}</code>
              <CopyButton value={created.key} />
            </div>
            <p className="hint">{t("gateway.consumers.plaintextHint")}</p>
          </div>
        ) : null}

        {canWrite ? (
          <>
            <h3 className="form-section">{t("gateway.consumers.createCredential")}</h3>
            <div className="form-grid">
              <Field label={t("common.name")} htmlFor="gateway-credential-name">
                <div className="field">
                  <input
                    id="gateway-credential-name"
                    value={name}
                    onChange={(event) => setName(event.target.value)}
                  />
                </div>
              </Field>

              <Field
                label={t("common.expires")}
                htmlFor="gateway-credential-expires"
                error={expiryInvalid ? t("gateway.consumers.expiryFuture") : null}
              >
                <div className="field">
                  <input
                    id="gateway-credential-expires"
                    type="datetime-local"
                    value={expiresAt}
                    onChange={(event) => setExpiresAt(event.target.value)}
                  />
                </div>
              </Field>

              <Field label={t("gateway.consumers.keyMode")} htmlFor="gateway-credential-mode">
                <div className="field">
                  <select
                    id="gateway-credential-mode"
                    value={mode}
                    onChange={(event) => setMode(event.target.value as "generate" | "import")}
                  >
                    <option value="generate">{t("gateway.consumers.generateKey")}</option>
                    <option value="import">{t("gateway.consumers.importKey")}</option>
                  </select>
                </div>
              </Field>

              {mode === "import" ? (
                <Field
                  label={t("gateway.consumers.importKey")}
                  htmlFor="gateway-credential-key"
                  hint={t("gateway.consumers.importKeyHint")}
                >
                  <div className="field">
                    <input
                      id="gateway-credential-key"
                      type="password"
                      autoComplete="new-password"
                      value={importedKey}
                      onChange={(event) => setImportedKey(event.target.value)}
                    />
                  </div>
                </Field>
              ) : null}

              <div className="span-2">
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={() => create.mutate()}
                  disabled={create.isPending || importInvalid || expiryInvalid}
                >
                  {create.isPending ? t("common.saving") : t("gateway.consumers.createCredential")}
                </button>
              </div>
            </div>
          </>
        ) : null}

        <h3 className="form-section">{t("gateway.consumers.credentials")}</h3>
        {credentials.isLoading ? (
          <div className="loading-block">
            <span className="spinner" aria-hidden="true" />
            {t("common.loading")}
          </div>
        ) : (credentials.data ?? []).length === 0 ? (
          <p className="hint">{t("gateway.consumers.credentialsEmpty")}</p>
        ) : (
          <ul className="credential-list">
            {(credentials.data ?? []).map((credential) => {
              const expired =
                credential.expiresAt !== null
                && new Date(credential.expiresAt).getTime() <= Date.now();
              const revoked = credential.revokedAt !== null;

              return (
                <li className="credential-row" key={credential.id}>
                  <div className="credential-main">
                    <b className="tnum">{credential.keyPrefix}…</b>
                    <span>{credential.name ?? t("common.none")}</span>
                  </div>
                  <span className="tnum credential-date">
                    {formatDateTime(credential.expiresAt, lang)}
                  </span>
                  <StatusMark
                    status={revoked || expired ? "disabled" : "active"}
                    label={
                      revoked
                        ? t("gateway.consumers.credentialRevokedLabel")
                        : expired
                          ? t("gateway.consumers.credentialExpired")
                          : t("status.active")
                    }
                  />
                  {canWrite && !revoked ? (
                    <button
                      type="button"
                      className="btn btn-small btn-quiet"
                      onClick={() => setRevokeTarget(credential)}
                    >
                      {t("common.revoke")}
                    </button>
                  ) : null}
                </li>
              );
            })}
          </ul>
        )}
      </Modal>

      {revokeTarget ? (
        <ConfirmDialog
          title={t("common.revoke")}
          message={t("gateway.consumers.revokeConfirm")}
          busy={revoke.isPending}
          onConfirm={() => revoke.mutate(revokeTarget.id)}
          onClose={() => setRevokeTarget(null)}
        />
      ) : null}
    </>
  );
}
