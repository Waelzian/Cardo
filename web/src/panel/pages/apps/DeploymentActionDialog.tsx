import { useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useState } from "react";
import { appsApi, errorMessage } from "@/panel/api";
import type { AppDeploymentDetail, AppManifestView } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  DeploymentActionFields,
  buildActionConfig,
  buildActionPortRequests,
  buildActionPortRows,
  buildActionSecrets,
  validateActionInputs,
  type ActionPortRow,
} from "./DeploymentActionFields";

export type DeploymentAction = "upgrade" | "reconfigure" | "rollback" | "remove";

export function DeploymentActionDialog({ kind, detail, onClose, onDone }: {
  kind: DeploymentAction;
  detail: AppDeploymentDetail;
  onClose: () => void;
  onDone: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [versionId, setVersionId] = useState(detail.packageVersionId);
  const [revisionId, setRevisionId] = useState(
    detail.revisions.find((item) => item.number !== detail.summary.targetRevisionNumber)?.id
      ?? detail.revisions[0]?.id
      ?? "",
  );
  const [config, setConfig] = useState<Record<string, string>>(detail.config);
  const [secrets, setSecrets] = useState<Record<string, string>>({});
  const [ports, setPorts] = useState<ActionPortRow[]>([]);
  const [purgeVolumes, setPurgeVolumes] = useState(false);
  const [localError, setLocalError] = useState<string | null>(null);

  const versions = useQuery({
    queryKey: ["app-package", detail.summary.packageId],
    queryFn: () => appsApi.packages.get(detail.summary.packageId),
    enabled: kind === "upgrade",
  });

  useEffect(() => {
    if (kind !== "upgrade") return;
    const list = versions.data?.versions;
    if (!list?.length) return;
    setVersionId((current) => {
      if (current && current !== detail.packageVersionId) return current;
      return list.find((item) => item.id !== detail.packageVersionId)?.id ?? list[0].id;
    });
  }, [kind, versions.data?.versions, detail.packageVersionId]);

  const manifestVersionId = kind === "upgrade"
    ? versionId
    : kind === "reconfigure"
      ? detail.packageVersionId
      : "";
  const needsManifest = kind === "upgrade" || kind === "reconfigure";
  const versionDetail = useQuery({
    queryKey: ["app-package-version", detail.summary.packageId, manifestVersionId],
    queryFn: () => appsApi.packages.getVersion(detail.summary.packageId, manifestVersionId),
    enabled: needsManifest && Boolean(manifestVersionId),
    staleTime: 60_000,
  });
  const manifest = useMemo<AppManifestView | null>(() => {
    if (!versionDetail.data?.manifest) return null;
    try {
      return JSON.parse(versionDetail.data.manifest) as AppManifestView;
    } catch {
      return null;
    }
  }, [versionDetail.data?.manifest]);

  useEffect(() => {
    if (!manifest) return;
    setConfig((current) => {
      const next = { ...current };
      for (const parameter of manifest.spec.parameters ?? []) {
        if (parameter.type !== "secret" && next[parameter.key] === undefined) {
          next[parameter.key] = parameter.default ?? "";
        }
      }
      return next;
    });
    setPorts(buildActionPortRows(manifest, detail.summary.ports));
    // 仅在 manifest 切换时重置表单，详情页定时刷新不应覆盖正在编辑的端口。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [manifest]);

  const mutation = useMutation({
    mutationFn: () => {
      switch (kind) {
        case "upgrade":
          return appsApi.deployments.requestOperation(detail.summary.id, {
            action: "upgrade",
            packageVersionId: versionId,
            config: buildActionConfig(manifest!, config),
            secrets: buildActionSecrets(manifest!, secrets),
            ports: buildActionPortRequests(ports),
          });
        case "reconfigure":
          return appsApi.deployments.requestOperation(detail.summary.id, {
            action: "reconfigure",
            config: buildActionConfig(manifest!, config),
            secrets: buildActionSecrets(manifest!, secrets),
            ports: buildActionPortRequests(ports),
          });
        case "rollback":
          return appsApi.deployments.requestOperation(detail.summary.id, {
            action: "rollback",
            targetRevisionId: revisionId,
          });
        case "remove":
          return appsApi.deployments.requestOperation(detail.summary.id, {
            action: "remove",
            purgeVolumes,
          });
      }
    },
    onSuccess: () => {
      notify("success", t("apps.operation.done"));
      onDone();
      onClose();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  function submit() {
    if (needsManifest && !manifest) {
      setLocalError(versionDetail.isError ? errorMessage(versionDetail.error) : t("common.loading"));
      return;
    }

    if (manifest && (kind === "upgrade" || kind === "reconfigure")) {
      const problem = validateActionInputs(
        manifest,
        config,
        secrets,
        detail.secretKeys,
        ports,
        t,
      );
      if (problem) {
        setLocalError(problem);
        return;
      }
    }

    setLocalError(null);
    mutation.mutate();
  }

  const titles: Record<DeploymentAction, Parameters<typeof t>[0]> = {
    upgrade: "apps.operation.upgradeTitle",
    reconfigure: "apps.operation.reconfigureTitle",
    rollback: "apps.operation.rollbackTitle",
    remove: "apps.operation.removeTitle",
  };
  const manifestLoading = needsManifest && !manifest && versionDetail.isLoading;
  const submitDisabled = manifestLoading || (needsManifest && !manifest);

  return (
    <Modal
      title={t(titles[kind])}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant={kind === "remove" ? "danger" : "primary"}
            busy={mutation.isPending}
            disabled={submitDisabled}
            onClick={submit}
          >
            {t(titles[kind])}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        {kind === "upgrade" && (
          <FormField id="upgrade-version" label={t("apps.operation.upgradeVersion")} required>
            <Select id="upgrade-version" value={versionId} onChange={(event) => setVersionId(event.target.value)}>
              {(versions.data?.versions ?? []).map((version) => (
                <option key={version.id} value={version.id}>{version.version}</option>
              ))}
            </Select>
          </FormField>
        )}

        {kind === "rollback" && (
          <FormField id="rollback-revision" label={t("apps.operation.rollbackRevision")} required>
            <Select id="rollback-revision" value={revisionId} onChange={(event) => setRevisionId(event.target.value)}>
              {detail.revisions.map((revision) => (
                <option key={revision.id} value={revision.id}>
                  #{revision.number} · {revision.packageVersion} · {revision.reason}
                </option>
              ))}
            </Select>
          </FormField>
        )}

        {needsManifest && manifestLoading && (
          <p className="f-field__hint" role="status">{t("common.loading")}</p>
        )}
        {needsManifest && versionDetail.isError && (
          <p className="apps-notice apps-notice--error" role="alert">
            {errorMessage(versionDetail.error)}
          </p>
        )}
        {needsManifest && manifest && (
          <DeploymentActionFields
            manifest={manifest}
            config={config}
            setConfig={setConfig}
            secrets={secrets}
            setSecrets={setSecrets}
            existingSecretKeys={detail.secretKeys}
            ports={ports}
            setPorts={setPorts}
            t={t}
          />
        )}

        {kind === "remove" && (
          <>
            <p className="f-field__hint">{t("apps.deployments.detail.deleteHint")}</p>
            <label className="f-check-option">
              <Checkbox checked={purgeVolumes} onChange={(event) => setPurgeVolumes(event.target.checked)} />
              <span>{t("apps.operation.purgeVolumes")}</span>
            </label>
            <p className="f-field__hint">{t("apps.operation.purgeVolumesHint")}</p>
          </>
        )}
        {localError && <p className="apps-notice apps-notice--error" role="alert">{localError}</p>}
      </div>
    </Modal>
  );
}
