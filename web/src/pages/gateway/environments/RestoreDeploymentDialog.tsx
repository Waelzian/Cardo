import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/api";
import type { GatewayEnvironment, RestorePreview, RestoreResult } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.close")}
          </button>
          <button
            type="button"
            className="btn"
            onClick={() => run.mutate(true)}
            disabled={run.isPending || !backup || !environmentId}
          >
            {t("gateway.backup.preview")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => run.mutate(false)}
            disabled={run.isPending || !preview?.canRestore || !name || !adminUrl || !adminKey || !viewerKey}
          >
            {t("gateway.backup.restore")}
          </button>
        </>
      }
    >
      <div className="form-grid form-grid--single">
        <Field label={t("gateway.backup.file")} htmlFor="restore-file">
          <div className="field">
            <input
              id="restore-file"
              type="file"
              accept="application/json,.json"
              onChange={(event) => void onFile(event.target.files?.[0] ?? null)}
            />
          </div>
        </Field>

        <Field label={t("gateway.backup.environment")} htmlFor="restore-env">
          <div className="field">
            <select
              id="restore-env"
              value={environmentId}
              onChange={(event) => setEnvironmentId(event.target.value)}
            >
              {environments.map((environment) => (
                <option key={environment.id} value={environment.id}>
                  {environment.name}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <Field label={t("gateway.backup.name")} htmlFor="restore-name">
          <div className="field">
            <input id="restore-name" value={name} onChange={(event) => setName(event.target.value)} />
          </div>
        </Field>

        <Field label={t("gateway.environments.adminUrl")} htmlFor="restore-admin-url">
          <div className="field">
            <input
              id="restore-admin-url"
              value={adminUrl}
              onChange={(event) => setAdminUrl(event.target.value)}
              placeholder="http://127.0.0.1:9180"
            />
          </div>
        </Field>

        <Field label={t("gateway.environments.dataPlaneUrl")} htmlFor="restore-data-url">
          <div className="field">
            <input
              id="restore-data-url"
              value={dataPlaneUrl}
              onChange={(event) => setDataPlaneUrl(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("gateway.environments.adminKey")} htmlFor="restore-admin-key">
          <div className="field">
            <input
              id="restore-admin-key"
              type="password"
              value={adminKey}
              onChange={(event) => setAdminKey(event.target.value)}
              autoComplete="new-password"
            />
          </div>
        </Field>

        <Field label={t("gateway.environments.viewerKey")} htmlFor="restore-viewer-key">
          <div className="field">
            <input
              id="restore-viewer-key"
              type="password"
              value={viewerKey}
              onChange={(event) => setViewerKey(event.target.value)}
              autoComplete="new-password"
            />
          </div>
        </Field>

        {preview ? (
          <>
            <p className="hint">
              {t("gateway.backup.counts")}: {preview.counts.applications} / {preview.counts.routes} /{" "}
              {preview.counts.clusters} / {preview.counts.certificates} / {preview.counts.consumers}
            </p>
            {preview.conflicts.length > 0 ? (
              <ul className="notice notice--error">
                {preview.conflicts.map((conflict) => (
                  <li key={conflict}>{conflict}</li>
                ))}
              </ul>
            ) : null}
            {preview.warnings.length > 0 ? (
              <ul className="notice">
                {preview.warnings.map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            ) : null}
          </>
        ) : null}

        {result ? (
          <p className="notice" role="status">
            {t("gateway.backup.restored")}: {result.deploymentId.slice(0, 8)}
          </p>
        ) : null}
      </div>
    </Modal>
  );
}
