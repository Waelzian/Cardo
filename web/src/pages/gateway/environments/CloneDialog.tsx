import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/api";
import type { CloneResult, DeploymentSummary } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

export function CloneDialog({
  source,
  deployments,
  onClose,
  onCloned,
}: {
  source: DeploymentSummary;
  deployments: DeploymentSummary[];
  onClose: () => void;
  onCloned: (result: CloneResult) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const targets = deployments.filter(
    (item) =>
      item.id !== source.id
      && item.applicationCount === 0
      && item.routeCount === 0
      && item.clusterCount === 0,
  );
  const [targetId, setTargetId] = useState(targets[0]?.id ?? "");

  const mutation = useMutation({
    mutationFn: () => deploymentsApi.clone(source.id, targetId),
    onSuccess: (result) => {
      notify(
        "success",
        t("gateway.environments.cloneDone", {
          applications: result.applications,
          routes: result.routes,
          clusters: result.clusters,
        }),
      );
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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={mutation.isPending || !targetId}
          >
            {mutation.isPending ? t("common.saving") : t("gateway.environments.clone")}
          </button>
        </>
      }
    >
      <Field label={t("gateway.environments.cloneTarget")} htmlFor="gateway-clone-target">
        <div className="field">
          <select
            id="gateway-clone-target"
            value={targetId}
            onChange={(event) => setTargetId(event.target.value)}
          >
            {targets.length === 0 ? (
              <option value="">{t("gateway.environments.deploymentEmpty")}</option>
            ) : (
              targets.map((deployment) => (
                <option key={deployment.id} value={deployment.id}>
                  {deployment.name}
                </option>
              ))
            )}
          </select>
        </div>
      </Field>
    </Modal>
  );
}
