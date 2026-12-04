import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/panel/api";
import type { GatewayEnvironment, RestorePreview, RestoreResult } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 从面板备份恢复到新部署：先 dry-run 预览冲突与计数，再创建。 */
export function RestoreDeploymentDialog({
  environments,
  defaultEnvironmentId,
  onClose,
}: {
  environments: GatewayEnvironment[];
  defaultEnvironmentId: string | null;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [environmentId, setEnvironmentId] = useState(
    defaultEnvironmentId ?? environments[0]?.id ?? "",
  );
  const [backup, setBackup] = useState("");
  const [name, setName] = useState("");
  const [adminUrl, setAdminUrl] = useState("");
  const [dataPlaneUrl, setDataPlaneUrl] = useState("");
  const [adminKey, setAdminKey] = useState("");
  const [viewerKey, setViewerKey] = useState("");
  const [preview, setPreview] = useState<RestorePreview | null>(null);
  const [result, setResult] = useState<RestoreResult | null>(null);

  const payload = (dryRun: boolean) => ({
    backup,
    name: name.trim(),
    adminUrl: adminUrl.trim(),
    dataPlaneUrl: dataPlaneUrl.trim() || null,
    adminKey: adminKey.trim(),
    viewerKey: viewerKey.trim(),
    dryRun,
  });

  const run = useMutation({
    mutationFn: (dryRun: boolean) => deploymentsApi.restore(environmentId, payload(dryRun)),
    onSuccess: (response) => {
      if ("canRestore" in response) {
        setPreview(response);
        return;
      }

      setResult(response);
      setPreview(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      notify("success", t("gateway.backup.restored"));
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  async function onFile(file: File | null) {
    if (!file) {
      return;
    }

    setBackup(await file.text());
    setPreview(null);
  }

  return (
    <Modal
      title={t("gateway.backup.restoreTitle")}
      description={t("gateway.backup.restoreHint")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>
          <Button
            variant="secondary"
            busy={run.isPending}
            disabled={!backup || !environmentId}
            onClick={() => run.mutate(true)}
          >
            {t("gateway.backup.preview")}
          </Button>
          <Button
            busy={run.isPending}
            disabled={!preview?.canRestore || !name || !adminUrl || !adminKey || !viewerKey}
            onClick={() => run.mutate(false)}
          >
            {t("gateway.backup.restore")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="restore-file" label={t("gateway.backup.file")} className="f-span-2">
          <Input
            type="file"
            accept="application/json,.json"
            onChange={(event) => void onFile(event.target.files?.[0] ?? null)}
          />
        </FormField>

        <FormField id="restore-env" label={t("gateway.backup.environment")}>
          <Select
            value={environmentId}
            onChange={(event) => setEnvironmentId(event.target.value)}
          >
            {environments.map((environment) => (
              <option key={environment.id} value={environment.id}>
                {environment.name}
              </option>
            ))}
          </Select>
        </FormField>

        <FormField id="restore-name" label={t("gateway.backup.name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} maxLength={128} />
        </FormField>

        <FormField id="restore-admin-url" label={t("gateway.environments.adminUrl")}>
          <Input
            value={adminUrl}
            onChange={(event) => setAdminUrl(event.target.value)}
            placeholder="http://127.0.0.1:9180"
          />
        </FormField>

        <FormField id="restore-data-url" label={t("gateway.environments.dataPlaneUrl")}>
          <Input
            value={dataPlaneUrl}
            onChange={(event) => setDataPlaneUrl(event.target.value)}
          />
        </FormField>

        <FormField id="restore-admin-key" label={t("gateway.environments.adminKey")}>
          <Input
            type="password"
            value={adminKey}
            onChange={(event) => setAdminKey(event.target.value)}
            autoComplete="new-password"
          />
        </FormField>

        <FormField id="restore-viewer-key" label={t("gateway.environments.viewerKey")}>
          <Input
            type="password"
            value={viewerKey}
            onChange={(event) => setViewerKey(event.target.value)}
            autoComplete="new-password"
          />
        </FormField>

        {preview ? (
          <>
            <p className="f-field__hint f-span-2">
              {t("gateway.backup.counts")}: {preview.counts.applications} / {preview.counts.routes} /{" "}
              {preview.counts.clusters} / {preview.counts.certificates} / {preview.counts.consumers}
            </p>
            {preview.conflicts.length > 0 ? (
              <ul className="f-notice f-notice--danger f-span-2">
                {preview.conflicts.map((conflict) => (
                  <li key={conflict}>{conflict}</li>
                ))}
              </ul>
            ) : null}
            {preview.warnings.length > 0 ? (
              <ul className="f-notice f-span-2">
                {preview.warnings.map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            ) : null}
          </>
        ) : null}

        {result ? (
          <p className="f-notice f-span-2" role="status">
            {t("gateway.backup.restored")}: {result.deploymentId.slice(0, 8)}
          </p>
        ) : null}
      </div>
    </Modal>
  );
}
