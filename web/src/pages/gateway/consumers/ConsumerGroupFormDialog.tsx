import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, consumerGroupsApi, errorMessage, fieldError } from "@/api";
import type { GatewayConsumerGroup } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { PluginEditor, toPluginPayload } from "../shared/plugins/PluginEditor";
import {
  filterByPosition,
  unavailableConfigured,
  type PluginValues,
} from "../shared/plugins/pluginModel";
import { useDeploymentPlugins } from "../shared/plugins/useDeploymentPlugins";

export function ConsumerGroupFormDialog({
  deploymentId,
  group,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  group: GatewayConsumerGroup | null;
  onClose: () => void;
  onSaved: (group: GatewayConsumerGroup) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(group?.name ?? "");
  const [description, setDescription] = useState(group?.description ?? "");
  const [enabled, setEnabled] = useState(group?.enabled ?? true);
  const [plugins, setPlugins] = useState<PluginValues>(
    (group?.plugins as PluginValues | undefined) ?? {},
  );
  const [pluginJsonErrors, setPluginJsonErrors] = useState(false);
  const [pluginServerErrors, setPluginServerErrors] =
    useState<Record<string, string[]> | null>(null);
  const [clearSecrets, setClearSecrets] = useState<string[]>([]);
  const [error, setError] = useState<unknown>(null);
  const { catalog, httpSchemas, loading: pluginsLoading, error: pluginsError, probed } =
    useDeploymentPlugins(deploymentId);

  const context = { position: "consumer_group", apiKey: false, upstreamScheme: null };
  const typed = filterByPosition(catalog?.typed ?? [], "consumer_group");
  const schemaPlugins = filterByPosition(catalog?.schemaDriven ?? [], "consumer_group");
  const unavailable = pluginsLoading || !probed
    ? {}
    : unavailableConfigured(plugins, [...typed, ...schemaPlugins], context);
  const hasUnavailable = Object.keys(unavailable).length > 0;

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        name: name.trim(),
        description: description.trim() || null,
        plugins: toPluginPayload(plugins),
        clearPluginSecrets: clearSecrets,
        enabled,
      };

      return group
        ? consumerGroupsApi.update(group.id, { ...payload, version: group.version ?? "" })
        : consumerGroupsApi.create(deploymentId, payload);
    },
    onSuccess: (saved) => {
      setPluginServerErrors(null);
      setClearSecrets([]);
      notify(
        "success",
        t(group ? "gateway.consumers.groupUpdated" : "gateway.consumers.groupCreated"),
      );
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      setPluginServerErrors(err instanceof ApiError ? (err.fieldErrors ?? null) : null);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(group ? "gateway.consumers.groupForm.edit" : "gateway.consumers.groupForm.create")}
      wide
      xl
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
            disabled={mutation.isPending || !name.trim() || pluginJsonErrors || hasUnavailable}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field label={t("common.name")} htmlFor="gateway-group-name" error={fieldError(error, "name")}>
          <div className="field">
            <input
              id="gateway-group-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="gateway-group-description">
          <div className="field">
            <input
              id="gateway-group-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>

        <div className="field-group span-2">
          <label className="check">
            <input
              type="checkbox"
              checked={enabled}
              onChange={(event) => setEnabled(event.target.checked)}
            />
            <span>{t("gateway.consumers.groupForm.enabled")}</span>
          </label>
          <span className="hint">{t("gateway.consumers.groupForm.pluginsHint")}</span>
        </div>
      </div>

      <h3 className="form-section">{t("gateway.consumers.groupPlugins")}</h3>
      <PluginEditor
        typed={typed}
        schemaPlugins={schemaPlugins}
        schemas={httpSchemas}
        value={plugins}
        onChange={setPlugins}
        onJsonErrorChange={setPluginJsonErrors}
        serverErrors={pluginServerErrors}
        onClearSecretsChange={setClearSecrets}
        context={context}
        unavailable={unavailable}
        catalog={{ loading: pluginsLoading, error: pluginsError, probed }}
      />
    </Modal>
  );
}
