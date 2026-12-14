import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { consumersApi, errorMessage, fieldError } from "@/panel/api";
import type { GatewayConsumer, GatewayConsumerGroup } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ConsumerFormDialog({ deploymentId, consumer, groups, onClose, onSaved }: {
  deploymentId: string;
  consumer: GatewayConsumer | null;
  groups: GatewayConsumerGroup[];
  onClose: () => void;
  onSaved: (consumer: GatewayConsumer) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [username, setUsername] = useState(consumer?.username ?? "");
  const [displayName, setDisplayName] = useState(consumer?.displayName ?? "");
  const [enabled, setEnabled] = useState(consumer?.enabled ?? true);
  const [groupId, setGroupId] = useState(consumer?.consumerGroupId ?? "");
  const [error, setError] = useState<unknown>(null);

  const usernameValid = /^[A-Za-z0-9_-]{1,64}$/.test(username.trim());

  const mutation = useMutation({
    mutationFn: () => consumer
      ? consumersApi.update(consumer.id, {
          displayName: displayName.trim(),
          enabled,
          consumerGroupId: groupId || null,
          version: consumer.version ?? "",
        })
      : consumersApi.create(deploymentId, {
          username: username.trim(),
          displayName: displayName.trim(),
          enabled,
          consumerGroupId: groupId || null,
        }),
    onSuccess: (saved) => {
      notify("success", t(consumer ? "gateway.consumers.updated" : "gateway.consumers.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(consumer ? "gateway.consumers.form.edit" : "gateway.consumers.form.create")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!displayName.trim() || (!consumer && !usernameValid)}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="gateway-consumer-username" label="username" required={!consumer}
          hint={consumer ? t("gateway.consumers.form.usernameImmutable") : t("gateway.consumers.form.usernameHint")}
          error={fieldError(error, "username")}>
          <Input value={username} disabled={Boolean(consumer)} autoFocus={!consumer}
            onChange={(event) => setUsername(event.target.value)} />
        </FormField>

        <FormField id="gateway-consumer-display-name" label={t("common.displayName")} required
          error={fieldError(error, "displayName")}>
          <Input value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
        </FormField>

        <FormField id="gateway-consumer-group" label={t("gateway.consumers.group")}>
          <Select value={groupId} onChange={(event) => setGroupId(event.target.value)}>
            <option value="">—</option>
            {groups.map((group) => <option key={group.id} value={group.id}>{group.name}</option>)}
          </Select>
        </FormField>

        <FormField id="gateway-consumer-enabled" label={t("gateway.consumers.form.enabled")}
          hint={t("gateway.consumers.form.enabledHint")}>
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>
      </div>
    </Modal>
  );
}
