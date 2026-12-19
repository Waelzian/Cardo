import { errorMessage, nativeResourcesApi } from "@/panel/api";
import type { NativeResourceKind } from "@/shared/api/types";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={importOne.isPending}
            disabled={resourceId.trim().length === 0}
            onClick={() => {
              setError(null);
              importOne.mutate();
            }}
          >
            {importOne.isPending
              ? t("common.saving")
              : t("gateway.nativeResources.importAction")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.nativeResources.importHint")}</p>

        <div className="f-form-grid">
          <FormField id="import-kind" label={t("gateway.nativeResources.dialog.kind")}>
            <Select
              value={kind}
              onChange={(event) => setKind(event.target.value as NativeResourceKind)}
            >
              {KINDS.map((item) => (
                <option key={item} value={item}>
                  {item}
                </option>
              ))}
            </Select>
          </FormField>
          <FormField
            id="import-resource-id"
            label={t("gateway.nativeResources.dialog.resourceId")}
          >
            <Input
              value={resourceId}
              maxLength={64}
              onChange={(event) => setResourceId(event.target.value)}
            />
          </FormField>
        </div>

        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
