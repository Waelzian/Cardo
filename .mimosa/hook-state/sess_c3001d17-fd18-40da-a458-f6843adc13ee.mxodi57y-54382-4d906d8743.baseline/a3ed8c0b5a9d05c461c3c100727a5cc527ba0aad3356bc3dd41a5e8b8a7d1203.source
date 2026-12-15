import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { errorMessage, nativeResourcesApi, resourcePatchesApi } from "@/panel/api";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { JsonTextInput } from "./plugins/JsonTextInput";

/**
 * 受管资源的字段补丁编辑器。补丁在保存时由后端编译整部署并做 schema 校验；
 * 这里只负责编辑、展示提示与删除。
 */
export function ResourcePatchDialog({
  deploymentId,
  kind,
  resourceId,
  onClose,
}: {
  deploymentId: string;
  kind: string;
  resourceId: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [value, setValue] = useState<unknown>({});
  const [jsonError, setJsonError] = useState<string | null>(null);
  const [version, setVersion] = useState<string | null>(null);
  const [warnings, setWarnings] = useState<string[]>([]);
  const [schemaValidated, setSchemaValidated] = useState<boolean | null>(null);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const native = useQuery({
    queryKey: ["gateway-native-resources", deploymentId],
    queryFn: () => nativeResourcesApi.list(deploymentId),
  });

  const patch = useQuery({
    queryKey: ["gateway-resource-patch", deploymentId, kind, resourceId],
    queryFn: () => resourcePatchesApi.get(deploymentId, kind, resourceId),
    enabled: native.data?.enabled === true,
  });

  // 数据到达时在渲染期同步一次，确保 JsonTextInput 首次挂载就拿到的不是空对象。
  const loadedKey = useRef<string | null>(null);
  const currentKey = patch.data ? patch.data.updatedAt ?? "empty" : null;

  if (patch.data && currentKey !== null && loadedKey.current !== currentKey) {
    loadedKey.current = currentKey;
    setValue(patch.data.patch ?? {});
    setVersion(patch.data.version ?? null);
  }

  const save = useMutation({
    mutationFn: () =>
      resourcePatchesApi.save(deploymentId, kind, resourceId, value, version),
    onSuccess: (result) => {
      setVersion(result.patch.version ?? null);
      setWarnings(result.warnings);
      setSchemaValidated(result.schemaValidated);
      notify("success", t("gateway.patch.saved"));
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
      queryClient.invalidateQueries({
        queryKey: ["gateway-resource-patch", deploymentId, kind, resourceId],
      });
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: () => resourcePatchesApi.remove(deploymentId, kind, resourceId),
    onSuccess: () => {
      notify("success", t("gateway.patch.deleted"));
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
      onClose();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const loading = native.isLoading
    || (native.data?.enabled === true && (patch.isLoading || !patch.isFetched));
  const enabled = native.data?.enabled === true;
  const hasPatch = patch.data?.updatedAt !== null && patch.data?.updatedAt !== undefined;

  return (
    <Modal
      title={t("gateway.patch.title")}
      description={`${kind} · ${resourceId}`}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>
          {enabled ? (
            <Button
              busy={save.isPending}
              disabled={jsonError !== null || value === undefined || loading}
              onClick={() => {
                setError(null);
                save.mutate();
              }}
            >
              {save.isPending ? t("common.saving") : t("gateway.patch.save")}
            </Button>
          ) : null}
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.patch.subtitle")}</p>
        <p className="f-field__hint">{t("gateway.patch.protected")}</p>

        {loading ? (
          <FormSkeleton label={t("gateway.patch.loading")} fields={3} />
        ) : !enabled ? (
          <p className="f-notice" role="status">{t("gateway.patch.disabled")}</p>
        ) : (
          <>
            <JsonTextInput
              key={patch.data?.updatedAt ?? "empty"}
              id="gateway-resource-patch"
              label={t("gateway.patch.title")}
              hint={t("gateway.patch.emptyHint")}
              value={value}
              rows={12}
              onChange={setValue}
              onError={setJsonError}
            />

            {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}

            {warnings.length > 0 ? (
              <div className="f-notice" role="status">
                <strong>{t("gateway.nativeResources.dialog.warnings")}</strong>
                <ul>
                  {warnings.map((item) => (
                    <li key={item}>{item}</li>
                  ))}
                </ul>
              </div>
            ) : null}

            {schemaValidated !== null ? (
              <p className="f-field__hint">
                {schemaValidated
                  ? t("gateway.patch.schemaValidated")
                  : t("gateway.patch.schemaSkipped")}
              </p>
            ) : null}

            {hasPatch ? (
              <div className="f-dialog-actions">
                {confirming ? (
                  <>
                    <span className="f-field__hint">{t("gateway.patch.delete")}?</span>
                    <Button
                      size="small"
                      variant="danger"
                      busy={remove.isPending}
                      onClick={() => remove.mutate()}
                    >
                      {t("gateway.patch.confirmDelete")}
                    </Button>
                    <Button size="small" variant="quiet" onClick={() => setConfirming(false)}>
                      {t("common.cancel")}
                    </Button>
                  </>
                ) : (
                  <Button size="small" variant="quiet" onClick={() => setConfirming(true)}>
                    {t("gateway.patch.delete")}
                  </Button>
                )}
              </div>
            ) : null}
          </>
        )}
      </div>
    </Modal>
  );
}
