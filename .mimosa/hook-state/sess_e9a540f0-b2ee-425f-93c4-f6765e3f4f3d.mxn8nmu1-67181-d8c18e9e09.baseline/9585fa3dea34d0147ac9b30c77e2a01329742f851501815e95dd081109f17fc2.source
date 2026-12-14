import { errorMessage, nativeResourcesApi } from "@/panel/api";
import type { NativeResource, NativeResourceKind } from "@/shared/api/types";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { JsonTextInput } from "../shared/plugins/JsonTextInput";

const KINDS: NativeResourceKind[] = ["service", "plugin_config", "proto"];

/** 新建/编辑原生资源：kind 与 ID 创建后不可改，密钥字段按行录入。 */
export function NativeResourceDialog({ deploymentId, initial, onClose, onSaved }: {
  deploymentId: string;
  initial: NativeResource | null;
  onClose: () => void;
  onSaved: (warnings: string[], schemaValidated: boolean) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const editing = initial !== null;
  const [kind, setKind] = useState<NativeResourceKind>(initial?.kind ?? "service");
  const [resourceId, setResourceId] = useState(initial?.resourceId ?? "");
  const [enabled, setEnabled] = useState(initial?.enabled ?? true);
  const [body, setBody] = useState<unknown>(initial?.body ?? {});
  const [secretText, setSecretText] = useState((initial?.secretFields ?? []).join("\n"));
  const [jsonError, setJsonError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const request = useMutation({
    mutationFn: () => {
      const secretFields = secretText
        .split("\n")
        .map((line) => line.trim())
        .filter((line) => line.length > 0);

      return editing
        ? nativeResourcesApi.update(deploymentId, initial.kind, initial.resourceId, {
            body,
            secretFields,
            enabled,
            version: initial.version ?? "",
          })
        : nativeResourcesApi.create(deploymentId, {
            kind,
            resourceId: resourceId.trim(),
            body,
            secretFields,
            enabled,
          });
    },
    onSuccess: (result) => {
      notify("success", editing
        ? t("gateway.nativeResources.updated")
        : t("gateway.nativeResources.created"));
      queryClient.invalidateQueries({ queryKey: ["gateway-native-resources", deploymentId] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
      onSaved(result.warnings, result.schemaValidated);
      onClose();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  return (
    <Modal
      title={editing
        ? t("gateway.nativeResources.dialog.editTitle")
        : t("gateway.nativeResources.dialog.createTitle")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={request.isPending}
            disabled={jsonError !== null || body === undefined}
            onClick={() => {
              setError(null);
              request.mutate();
            }}
          >
            {request.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="native-kind" label={t("gateway.nativeResources.dialog.kind")}>
          <Select value={kind} disabled={editing}
            onChange={(event) => setKind(event.target.value as NativeResourceKind)}>
            {KINDS.map((item) => <option key={item} value={item}>{item}</option>)}
          </Select>
        </FormField>
        <FormField id="native-resource-id" label={t("gateway.nativeResources.dialog.resourceId")}
          hint={t("gateway.nativeResources.dialog.resourceIdHint")} required={!editing}>
          <Input value={resourceId} disabled={editing} maxLength={64}
            onChange={(event) => setResourceId(event.target.value)} autoFocus={!editing} />
        </FormField>
        <FormField id="native-enabled" label={t("gateway.nativeResources.dialog.enabled")}>
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>
      </div>

      <JsonTextInput
        id="native-body"
        label={t("gateway.nativeResources.dialog.body")}
        hint={t("gateway.nativeResources.dialog.bodyHint")}
        value={body}
        rows={14}
        onChange={setBody}
        onError={setJsonError}
      />

      <FormField
        id="native-secret-fields"
        label={t("gateway.nativeResources.dialog.secretFields")}
        hint={t("gateway.nativeResources.dialog.secretFieldsHint")}
      >
        <Textarea rows={3} spellCheck={false} value={secretText}
          placeholder="plugins.jwt-auth.secret"
          onChange={(event) => setSecretText(event.target.value)} />
      </FormField>

      {error ? <p className="f-form-error" role="alert">{error}</p> : null}
    </Modal>
  );
}
