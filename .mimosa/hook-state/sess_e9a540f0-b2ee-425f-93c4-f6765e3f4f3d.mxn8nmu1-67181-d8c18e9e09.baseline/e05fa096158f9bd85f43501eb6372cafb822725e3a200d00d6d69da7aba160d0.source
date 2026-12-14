import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { consumersApi, errorMessage, pluginCatalogApi } from "@/panel/api";
import type {
  ConsumerCredential,
  CreatedConsumerCredential,
  GatewayConsumer,
} from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { CopyButton } from "@/shared/components/ui/CopyButton";
import { ListSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { parseSchema } from "../shared/plugins/pluginModel";
import { SchemaFields } from "../shared/plugins/SchemaFields";

export function CredentialsDialog({ consumer, canWrite, onClose }: {
  consumer: GatewayConsumer;
  canWrite: boolean;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [type, setType] = useState("key-auth");
  const [name, setName] = useState("");
  const [expiresAt, setExpiresAt] = useState("");
  const [config, setConfig] = useState<Record<string, unknown>>({});
  const [created, setCreated] = useState<CreatedConsumerCredential | null>(null);
  const [revokeTarget, setRevokeTarget] = useState<ConsumerCredential | null>(null);

  const catalog = useQuery({
    queryKey: ["gateway-plugin-catalog", consumer.deploymentId],
    queryFn: () => pluginCatalogApi.deployment(consumer.deploymentId),
    staleTime: 120_000,
  });
  const credentialTypes = useMemo(
    () => catalog.data?.credentialTypes ?? [],
    [catalog.data?.credentialTypes],
  );
  const selectedType = credentialTypes.find((item) => item.type === type);
  const schema = useMemo(
    () => (selectedType ? parseSchema(selectedType.schema) : null),
    [selectedType],
  );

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
      type,
      name: name.trim() || null,
      config,
      key: null,
      expiresAt: expiresAt ? new Date(expiresAt).toISOString() : null,
    }),
    onSuccess: (result) => {
      setCreated(result);
      setName("");
      setExpiresAt("");
      setConfig({});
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
            {Object.entries(created.secrets).map(([field, value]) => (
              <div key={field} className="workspace-inline-actions">
                <small className="mono">{field}</small>
                <code className="f-code-block">{value}</code>
                <CopyButton value={value} />
              </div>
            ))}
            <p className="f-field__hint">{t("gateway.consumers.plaintextHint")}</p>
          </div>
        ) : null}

        {canWrite ? (
          <>
            <h3 className="f-permission-title">{t("gateway.consumers.createCredential")}</h3>
            {catalog.isLoading ? (
              <ListSkeleton label={t("common.loading")} rows={3} />
            ) : credentialTypes.length === 0 ? (
              <p className="f-field__hint">{t("gateway.consumers.credentialTypeUnavailable")}</p>
            ) : (
              <div className="f-form-grid">
                <FormField id="gateway-credential-type" label={t("gateway.consumers.credentialType")}>
                  <Select
                    value={type}
                    onChange={(event) => {
                      setType(event.target.value);
                      setConfig({});
                    }}
                  >
                    {credentialTypes.map((item) => (
                      <option key={item.type} value={item.type}>{item.type}</option>
                    ))}
                  </Select>
                </FormField>

                <FormField id="gateway-credential-name" label={t("common.name")}>
                  <Input value={name} onChange={(event) => setName(event.target.value)} />
                </FormField>

                <FormField id="gateway-credential-expires" label={t("common.expires")}
                  error={expiryInvalid ? t("gateway.consumers.expiryFuture") : undefined}>
                  <Input type="datetime-local" value={expiresAt}
                    onChange={(event) => setExpiresAt(event.target.value)} />
                </FormField>

                <div className="f-span-2">
                  <SchemaFields
                    plugin={type}
                    schema={schema}
                    value={config}
                    onChange={setConfig}
                    secretFields={selectedType?.secretFields ?? []}
                  />
                </div>

                <div className="f-span-2">
                  <Button variant="primary" onClick={() => create.mutate()} busy={create.isPending}
                    disabled={expiryInvalid || !selectedType}>
                    {create.isPending ? t("common.saving") : t("gateway.consumers.createCredential")}
                  </Button>
                </div>
              </div>
            )}
          </>
        ) : null}

        <h3 className="f-permission-title">{t("gateway.consumers.credentials")}</h3>
        {credentials.isLoading ? (
          <ListSkeleton label={t("common.loading")} rows={3} />
        ) : (credentials.data ?? []).length === 0 ? (
          <p>{t("gateway.consumers.credentialsEmpty")}</p>
        ) : (
          <ul className="workspace-list workspace-list--plain">
            {(credentials.data ?? []).map((credential) => {
              const expired = credential.expiresAt !== null
                && new Date(credential.expiresAt).getTime() <= Date.now();
              const revoked = credential.revokedAt !== null;

              return (
                <li key={credential.id}>
                  <span>
                    <StatusBadge tone="neutral">{credential.type}</StatusBadge>
                    <b className="mono">
                      {credential.identifier ?? (credential.secretPrefix ? `${credential.secretPrefix}…` : "—")}
                    </b>
                    <small>{credential.name ?? t("common.none")}</small>
                  </span>
                  <span className="workspace-inline-actions">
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
