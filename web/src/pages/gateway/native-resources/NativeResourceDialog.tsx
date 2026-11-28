import { errorMessage, nativeResourcesApi } from "@/api";
import type { NativeResource, NativeResourceKind } from "@/api/types";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { JsonTextInput } from "../shared/plugins/JsonTextInput";

const KINDS: NativeResourceKind[] = ["service", "plugin_config", "proto"];

/** 新建/编辑原生资源：kind 与 ID 创建后不可改，密钥字段按行录入。 */
export function NativeResourceDialog({
  deploymentId,
  initial,
  onClose,
  onSaved,
}: {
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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            disabled={request.isPending || jsonError !== null || body === undefined}
            onClick={() => {
              setError(null);
              request.mutate();
            }}
          >
            {request.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field label={t("gateway.nativeResources.dialog.kind")} htmlFor="native-kind">
          <div className="field">
            <select
              id="native-kind"
              value={kind}
              disabled={editing}
              onChange={(event) => setKind(event.target.value as NativeResourceKind)}
            >
              {KINDS.map((item) => (
                <option key={item} value={item}>
                  {item}
                </option>
              ))}
            </select>
          </div>
        </Field>
        <Field
          label={t("gateway.nativeResources.dialog.resourceId")}
          htmlFor="native-resource-id"
          hint={t("gateway.nativeResources.dialog.resourceIdHint")}
        >
          <div className="field">
            <input
              id="native-resource-id"
              value={resourceId}
              disabled={editing}
              maxLength={64}
              onChange={(event) => setResourceId(event.target.value)}
            />
          </div>
        </Field>
      </div>

      <label className="checkbox">
        <input
          type="checkbox"
          checked={enabled}
          onChange={(event) => setEnabled(event.target.checked)}
        />
        {t("gateway.nativeResources.dialog.enabled")}
      </label>

      <JsonTextInput
        id="native-body"
        label={t("gateway.nativeResources.dialog.body")}
        hint={t("gateway.nativeResources.dialog.bodyHint")}
        value={body}
        rows={14}
        onChange={setBody}
        onError={setJsonError}
      />

      <Field
        label={t("gateway.nativeResources.dialog.secretFields")}
        htmlFor="native-secret-fields"
        hint={t("gateway.nativeResources.dialog.secretFieldsHint")}
      >
        <div className="field field-area">
          <textarea
            id="native-secret-fields"
            rows={3}
            spellCheck={false}
            value={secretText}
            placeholder="plugins.jwt-auth.secret"
            onChange={(event) => setSecretText(event.target.value)}
          />
        </div>
      </Field>

      {error ? <p className="notice notice--error">{error}</p> : null}
    </Modal>
  );
}
