import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { consumersApi, errorMessage } from "@/api";
import type { ConsumerCredential, CreatedConsumerCredential, GatewayConsumer } from "@/api/types";
import { Button } from "@/components/ui/Button";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { CopyButton } from "@/components/ui/CopyButton";
import { Skeleton, StatusBadge } from "@/components/ui/Feedback";
import { FormField, Input, Select } from "@/components/ui/FormControls";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function CredentialsDialog({ consumer, canWrite, onClose }: {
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
    mutationFn: () => consumersApi.createCredential(consumer.id, {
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
  const importInvalid = mode === "import"
    && (imported.length < 32 || imported.length > 256 || /\s/.test(imported));
  const expiryInvalid = Boolean(expiresAt) && new Date(expiresAt).getTime() <= Date.now();

  return (
    <>
      <Modal
        title={t("gateway.consumers.credentialsTitle", { name: consumer.displayName })}
        wide
        onClose={onClose}
        footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
      >
        {created ? (
          <div className="f-notice" role="status">
            <b>{t("gateway.consumers.plaintextOnce")}</b>
            <code className="f-code-block">{created.key}</code>
            <div className="identity-inline-actions"><CopyButton value={created.key} /></div>
            <p className="f-field__hint">{t("gateway.consumers.plaintextHint")}</p>
          </div>
        ) : null}

        {canWrite ? (
          <>
            <h3 className="f-permission-title">{t("gateway.consumers.createCredential")}</h3>
            <div className="f-form-grid">
              <FormField id="gateway-credential-name" label={t("common.name")}>
                <Input value={name} onChange={(event) => setName(event.target.value)} />
              </FormField>

              <FormField id="gateway-credential-expires" label={t("common.expires")}
                error={expiryInvalid ? t("gateway.consumers.expiryFuture") : undefined}>
                <Input type="datetime-local" value={expiresAt}
                  onChange={(event) => setExpiresAt(event.target.value)} />
              </FormField>

              <FormField id="gateway-credential-mode" label={t("gateway.consumers.keyMode")}>
                <Select value={mode} onChange={(event) => setMode(event.target.value as "generate" | "import")}>
                  <option value="generate">{t("gateway.consumers.generateKey")}</option>
                  <option value="import">{t("gateway.consumers.importKey")}</option>
                </Select>
              </FormField>

              {mode === "import" ? (
                <FormField id="gateway-credential-key" label={t("gateway.consumers.importKey")}
                  hint={t("gateway.consumers.importKeyHint")}>
                  <Input type="password" autoComplete="new-password" value={importedKey}
                    onChange={(event) => setImportedKey(event.target.value)} />
                </FormField>
              ) : null}

              <div className="f-span-2">
                <Button variant="primary" onClick={() => create.mutate()} busy={create.isPending}
                  disabled={importInvalid || expiryInvalid}>
                  {create.isPending ? t("common.saving") : t("gateway.consumers.createCredential")}
                </Button>
              </div>
            </div>
          </>
        ) : null}

        <h3 className="f-permission-title">{t("gateway.consumers.credentials")}</h3>
        {credentials.isLoading ? (
          <Skeleton label={t("common.loading")} lines={3} />
        ) : (credentials.data ?? []).length === 0 ? (
          <p>{t("gateway.consumers.credentialsEmpty")}</p>
        ) : (
          <ul className="identity-list">
            {(credentials.data ?? []).map((credential) => {
              const expired = credential.expiresAt !== null
                && new Date(credential.expiresAt).getTime() <= Date.now();
              const revoked = credential.revokedAt !== null;

              return (
                <li key={credential.id}>
                  <span>
                    <b className="mono">{credential.keyPrefix}…</b>
                    <small>{credential.name ?? t("common.none")}</small>
                  </span>
                  <span className="identity-inline-actions">
                    <small>{formatDateTime(credential.expiresAt, lang)}</small>
                    <StatusBadge tone={revoked || expired ? "neutral" : "success"}>
                      {revoked
                        ? t("gateway.consumers.credentialRevokedLabel")
                        : expired
                          ? t("gateway.consumers.credentialExpired")
                          : t("status.active")}
                    </StatusBadge>
                    {canWrite && !revoked ? (
                      <Button size="small" variant="danger" onClick={() => setRevokeTarget(credential)}>
                        {t("common.revoke")}
                      </Button>
                    ) : null}
                  </span>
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
