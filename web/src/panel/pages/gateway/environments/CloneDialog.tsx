import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/panel/api";
import type { CloneResult, DeploymentSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function CloneDialog({ source, deployments, onClose, onCloned }: {
  source: DeploymentSummary;
  deployments: DeploymentSummary[];
  onClose: () => void;
  onCloned: (result: CloneResult) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const targets = deployments.filter((item) =>
    item.id !== source.id
    && item.applicationCount === 0
    && item.routeCount === 0
    && item.clusterCount === 0);
  const [targetId, setTargetId] = useState(targets[0]?.id ?? "");

  const mutation = useMutation({
    mutationFn: () => deploymentsApi.clone(source.id, targetId),
    onSuccess: (result) => {
      notify("success", t("gateway.environments.cloneDone", {
        applications: result.applications,
        routes: result.routes,
        clusters: result.clusters,
      }));
      onCloned(result);
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  return (
    <Modal
      title={t("gateway.environments.cloneTitle")}
      description={t("gateway.environments.cloneHint")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!targetId}>
            {mutation.isPending ? t("common.saving") : t("gateway.environments.clone")}
          </Button>
        </>
      }
    >
      <FormField id="gateway-clone-target" label={t("gateway.environments.cloneTarget")} required>
        <Select value={targetId} onChange={(event) => setTargetId(event.target.value)}>
          {targets.length === 0 ? (
            <option value="">{t("gateway.environments.deploymentEmpty")}</option>
          ) : targets.map((deployment) => (
            <option key={deployment.id} value={deployment.id}>{deployment.name}</option>
          ))}
        </Select>
      </FormField>
    </Modal>
  );
}
