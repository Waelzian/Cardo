import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage, fieldError } from "@/api";
import type { DeploymentSummary } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

export function DeploymentFormDialog({
  environmentId,
  deployment,
  onClose,
  onSaved,
}: {
  environmentId: string;
  deployment: DeploymentSummary | null;
  onClose: () => void;
  onSaved: (deployment: DeploymentSummary) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(deployment?.name ?? "");
  const [adminUrl, setAdminUrl] = useState(deployment?.adminUrl ?? "http://127.0.0.1:9180");
  const [dataPlaneUrl, setDataPlaneUrl] = useState(deployment?.dataPlaneUrl ?? "");
  const [adminKey, setAdminKey] = useState("");
  const [viewerKey, setViewerKey] = useState("");
  const [sortOrder, setSortOrder] = useState(deployment?.sortOrder ?? 0);
  const [error, setError] = useState<unknown>(null);
  const editing = Boolean(deployment);

  const dataPlaneValid = (() => {
    const text = dataPlaneUrl.trim();
    if (!text) {
      return true;
    }

    try {
      const url = new URL(text);
      return url.protocol === "http:" || url.protocol === "https:";
    } catch {
      return false;
    }
  })();

  const mutation = useMutation({
    mutationFn: () => {
      if (deployment) {
        return deploymentsApi.update(deployment.id, {
          name: name.trim(),
          adminUrl: adminUrl.trim(),
          dataPlaneUrl: dataPlaneUrl.trim() || null,
          sortOrder,
          version: deployment.version ?? "",
        });
      }

      return deploymentsApi.create(environmentId, {
        name: name.trim(),
        adminUrl: adminUrl.trim(),
        dataPlaneUrl: dataPlaneUrl.trim() || null,
        adminKey: adminKey.trim(),
        viewerKey: viewerKey.trim(),
        sortOrder,
      });
    },
    onSuccess: (saved) => {
      notify(
        "success",
        t(
          editing
            ? "gateway.environments.deploymentUpdated"
            : "gateway.environments.deploymentCreated",
        ),
      );
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(
        editing
          ? "gateway.environments.editDeploymentTitle"
          : "gateway.environments.createDeploymentTitle",
      )}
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
            disabled={
              mutation.isPending
              || !name.trim()
              || !adminUrl.trim()
              || !dataPlaneValid
              || (!editing && (!adminKey.trim() || !viewerKey.trim()))
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid form-grid--single">
        <Field
          label={t("gateway.environments.name")}
          htmlFor="gateway-dep-name"
          error={fieldError(error, "name")}
        >
          <div className="field">
            <input
              id="gateway-dep-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>

        <Field
          label={t("gateway.environments.adminUrl")}
          htmlFor="gateway-dep-url"
          error={fieldError(error, "adminUrl")}
        >
          <div className="field">
            <input
              id="gateway-dep-url"
              value={adminUrl}
              onChange={(event) => setAdminUrl(event.target.value)}
              placeholder="http://127.0.0.1:9180"
            />
          </div>
        </Field>

        <Field
          label={t("gateway.environments.dataPlaneUrl")}
          htmlFor="gateway-dep-data-plane-url"
          hint={t("gateway.environments.dataPlaneUrlHint")}
          error={
            dataPlaneValid
              ? fieldError(error, "dataPlaneUrl")
              : t("gateway.environments.dataPlaneUrlInvalid")
          }
        >
          <div className="field">
            <input
              id="gateway-dep-data-plane-url"
              value={dataPlaneUrl}
              onChange={(event) => setDataPlaneUrl(event.target.value)}
              placeholder="https://gateway.example.com"
            />
          </div>
        </Field>

        {!editing ? (
          <>
            <Field label={t("gateway.environments.adminKey")} htmlFor="gateway-dep-admin-key">
              <div className="field">
                <input
                  id="gateway-dep-admin-key"
                  type="password"
                  value={adminKey}
                  onChange={(event) => setAdminKey(event.target.value)}
                  autoComplete="new-password"
                />
              </div>
            </Field>

            <Field label={t("gateway.environments.viewerKey")} htmlFor="gateway-dep-viewer-key">
              <div className="field">
                <input
                  id="gateway-dep-viewer-key"
                  type="password"
                  value={viewerKey}
                  onChange={(event) => setViewerKey(event.target.value)}
                  autoComplete="new-password"
                />
              </div>
            </Field>

            <p className="hint">{t("gateway.environments.keysHint")}</p>
          </>
        ) : null}

        <Field label={t("gateway.environments.sortOrder")} htmlFor="gateway-dep-sort">
          <div className="field">
            <input
              id="gateway-dep-sort"
              type="number"
              value={sortOrder}
              onChange={(event) => setSortOrder(Number(event.target.value) || 0)}
            />
          </div>
        </Field>
      </div>
    </Modal>
  );
}
