import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { appsApi, errorMessage } from "@/panel/api";
import type { AppDeploymentDetail } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
  const [revisionId, setRevisionId] = useState(detail.revisions[0]?.id ?? "");
  const [config, setConfig] = useState<Record<string, string>>(detail.config);
  const [secrets, setSecrets] = useState<Record<string, string>>({});
  const [purgeVolumes, setPurgeVolumes] = useState(false);

  const versions = useQuery({
    queryKey: ["app-package", detail.summary.packageId],
    queryFn: () => appsApi.packages.get(detail.summary.packageId),
    enabled: kind === "upgrade",
  });

  const mutation = useMutation({
    mutationFn: () => {
      switch (kind) {
        case "upgrade":
          return appsApi.deployments.requestOperation(detail.summary.id, {
            action: "upgrade",
            packageVersionId: versionId,
          });
        case "reconfigure":
          return appsApi.deployments.requestOperation(detail.summary.id, {
            action: "reconfigure",
            config,
            secrets,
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

  const titles: Record<DeploymentAction, Parameters<typeof t>[0]> = {
    upgrade: "apps.operation.upgradeTitle",
    reconfigure: "apps.operation.reconfigureTitle",
    rollback: "apps.operation.rollbackTitle",
    remove: "apps.operation.removeTitle",
  };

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
            onClick={() => mutation.mutate()}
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

        {kind === "reconfigure" && (
          <>
            {Object.keys(config).map((key) => (
              <FormField key={key} id={`reconfigure-${key}`} label={key}>
                <Input
                  id={`reconfigure-${key}`}
                  value={config[key]}
                  onChange={(event) => setConfig((current) => ({ ...current, [key]: event.target.value }))}
                />
              </FormField>
            ))}
            {detail.secretKeys.map((key) => (
              <FormField key={key} id={`reconfigure-secret-${key}`} label={key} hint={t("apps.wizard.secretHint")}>
                <Input
                  id={`reconfigure-secret-${key}`}
                  type="password"
                  autoComplete="new-password"
                  value={secrets[key] ?? ""}
                  onChange={(event) => setSecrets((current) => ({ ...current, [key]: event.target.value }))}
                />
              </FormField>
            ))}
          </>
        )}

        {kind === "remove" && (
          <>
            <p className="f-field__hint">{t("apps.deployments.detail.deleteHint")}</p>
            <label className="f-choice-field">
              <Checkbox checked={purgeVolumes} onChange={(event) => setPurgeVolumes(event.target.checked)} />
              <span>{t("apps.operation.purgeVolumes")}</span>
            </label>
            <p className="f-field__hint">{t("apps.operation.purgeVolumesHint")}</p>
          </>
        )}
      </div>
    </Modal>
  );
}
