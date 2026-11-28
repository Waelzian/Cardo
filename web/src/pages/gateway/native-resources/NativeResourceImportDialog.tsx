import { errorMessage, nativeResourcesApi } from "@/api";
import type { NativeResourceKind } from "@/api/types";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

const KINDS: NativeResourceKind[] = ["service", "plugin_config", "proto"];

/** 从数据面按 (kind, id) 读取并纳管现有资源；不修改 APISIX 中的原值。 */
export function NativeResourceImportDialog({
  deploymentId,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  onClose: () => void;
  onSaved: (warnings: string[], schemaValidated: boolean) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [kind, setKind] = useState<NativeResourceKind>("service");
  const [resourceId, setResourceId] = useState("");
  const [error, setError] = useState<string | null>(null);

  const importOne = useMutation({
    mutationFn: () => nativeResourcesApi.importOne(deploymentId, kind, resourceId.trim()),
    onSuccess: (result) => {
      notify("success", t("gateway.nativeResources.imported"));
      queryClient.invalidateQueries({ queryKey: ["gateway-native-resources", deploymentId] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
      onSaved(result.warnings, result.schemaValidated);
      onClose();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  return (
    <Modal
      title={t("gateway.nativeResources.importTitle")}
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            disabled={importOne.isPending || resourceId.trim().length === 0}
            onClick={() => {
              setError(null);
              importOne.mutate();
            }}
          >
            {importOne.isPending
              ? t("common.saving")
              : t("gateway.nativeResources.importAction")}
          </button>
        </>
      }
    >
      <p className="hint">{t("gateway.nativeResources.importHint")}</p>

      <div className="form-grid">
        <Field label={t("gateway.nativeResources.dialog.kind")} htmlFor="import-kind">
          <div className="field">
            <select
              id="import-kind"
              value={kind}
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
          htmlFor="import-resource-id"
        >
          <div className="field">
            <input
              id="import-resource-id"
              value={resourceId}
              maxLength={64}
              onChange={(event) => setResourceId(event.target.value)}
            />
          </div>
        </Field>
      </div>

      {error ? <p className="notice notice--error">{error}</p> : null}
    </Modal>
  );
}
