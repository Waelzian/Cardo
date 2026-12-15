import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, consumerGroupsApi, errorMessage, fieldError } from "@/panel/api";
import type { GatewayConsumerGroup } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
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

  const context = { position: "consumer_group", apiKey: false, upstreamScheme: null, plane: "none" as const };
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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!name.trim() || pluginJsonErrors || hasUnavailable}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="gateway-group-name" label={t("common.name")} required error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} autoFocus />
        </FormField>

        <FormField id="gateway-group-description" label={t("common.description")}>
          <Input value={description} onChange={(event) => setDescription(event.target.value)} />
        </FormField>

        <FormField id="gateway-group-enabled" label={t("gateway.consumers.groupForm.enabled")}
          hint={t("gateway.consumers.groupForm.pluginsHint")} className="f-span-2">
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>
      </div>

      <h3 className="f-permission-title">{t("gateway.consumers.groupPlugins")}</h3>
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
