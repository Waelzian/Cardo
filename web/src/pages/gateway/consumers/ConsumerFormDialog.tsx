import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { consumersApi, errorMessage, fieldError } from "@/api";
import type { GatewayConsumer, GatewayConsumerGroup } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

export function ConsumerFormDialog({
  deploymentId,
  consumer,
  groups,
  onClose,
  onSaved,
}: {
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
    mutationFn: () =>
      consumer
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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={
              mutation.isPending
              || !displayName.trim()
              || (!consumer && !usernameValid)
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid form-grid--single">
        <Field
          label="username"
          htmlFor="gateway-consumer-username"
          hint={consumer ? t("gateway.consumers.form.usernameImmutable") : t("gateway.consumers.form.usernameHint")}
          error={fieldError(error, "username")}
        >
          <div className="field">
            <input
              id="gateway-consumer-username"
              value={username}
              disabled={Boolean(consumer)}
              autoFocus={!consumer}
              onChange={(event) => setUsername(event.target.value)}
            />
          </div>
        </Field>

        <Field
          label={t("common.displayName")}
          htmlFor="gateway-consumer-display-name"
          error={fieldError(error, "displayName")}
        >
          <div className="field">
            <input
              id="gateway-consumer-display-name"
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("gateway.consumers.group")} htmlFor="gateway-consumer-group">
          <div className="field">
            <select
              id="gateway-consumer-group"
              value={groupId}
              onChange={(event) => setGroupId(event.target.value)}
            >
              <option value="">—</option>
              {groups.map((group) => (
                <option key={group.id} value={group.id}>
                  {group.name}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <div className="field-group">
          <label className="check">
            <input
              type="checkbox"
              checked={enabled}
              onChange={(event) => setEnabled(event.target.checked)}
            />
            <span>{t("gateway.consumers.form.enabled")}</span>
          </label>
          <span className="hint">{t("gateway.consumers.form.enabledHint")}</span>
        </div>
      </div>
    </Modal>
  );
}
