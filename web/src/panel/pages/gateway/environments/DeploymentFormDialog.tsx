import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage, fieldError } from "@/panel/api";
import type { DeploymentSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select, Switch } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function DeploymentFormDialog({ environmentId, deployment, onClose, onSaved }: {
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
  const [kind, setKind] = useState<"managed" | "external">("external");
  const [certificatePush, setCertificatePush] = useState(false);
  const [cardoAuthVersion, setCardoAuthVersion] = useState("");
  const [error, setError] = useState<unknown>(null);
  const editing = Boolean(deployment);

  const dataPlaneValid = (() => {
    const text = dataPlaneUrl.trim();
    if (!text) return true;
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
        kind,
        certificatePushEnabled: certificatePush,
        cardoAuthVersion: cardoAuthVersion.trim() || null,
      });
    },
    onSuccess: (saved) => {
      notify("success", t(editing
        ? "gateway.environments.deploymentUpdated"
        : "gateway.environments.deploymentCreated"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(editing
        ? "gateway.environments.editDeploymentTitle"
        : "gateway.environments.createDeploymentTitle")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            onClick={() => mutation.mutate()}
            busy={mutation.isPending}
            disabled={!name.trim() || !adminUrl.trim() || !dataPlaneValid
              || (!editing && (!adminKey.trim() || !viewerKey.trim()))}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="gateway-dep-name" label={t("gateway.environments.name")} required error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} autoFocus />
        </FormField>
        <FormField id="gateway-dep-url" label={t("gateway.environments.adminUrl")} required
          error={fieldError(error, "adminUrl")}>
          <Input value={adminUrl} onChange={(event) => setAdminUrl(event.target.value)}
            placeholder="http://127.0.0.1:9180" />
        </FormField>
        <FormField
          id="gateway-dep-data-plane-url"
          label={t("gateway.environments.dataPlaneUrl")}
          hint={t("gateway.environments.dataPlaneUrlHint")}
          error={dataPlaneValid ? fieldError(error, "dataPlaneUrl") : t("gateway.environments.dataPlaneUrlInvalid")}
        >
          <Input value={dataPlaneUrl} onChange={(event) => setDataPlaneUrl(event.target.value)}
            placeholder="https://gateway.example.com" />
        </FormField>

        {!editing ? (
          <>
            <FormField id="gateway-dep-kind" label={t("gateway.registry.form.kind")}
              hint={t(kind === "managed"
                ? "gateway.registry.kind.managedHint"
                : "gateway.registry.kind.externalHint")}>
              <Select value={kind} onChange={(event) => {
                const next = event.target.value as "managed" | "external";
                setKind(next);
                setCertificatePush(next === "managed");
              }}>
                <option value="managed">{t("gateway.registry.kind.managed")}</option>
                <option value="external">{t("gateway.registry.kind.external")}</option>
              </Select>
            </FormField>
            <FormField id="gateway-dep-cert-push" label={t("gateway.registry.form.certificatePush")}
              hint={t("gateway.registry.form.certificatePushHint")}>
              <Switch checked={certificatePush}
                onChange={(event) => setCertificatePush(event.target.checked)} />
            </FormField>
            <FormField id="gateway-dep-cardo-auth" label={t("gateway.registry.form.cardoAuthVersion")}
              hint={t("gateway.registry.form.cardoAuthVersionHint")}>
              <Input value={cardoAuthVersion} maxLength={50} placeholder="0.1"
                onChange={(event) => setCardoAuthVersion(event.target.value)} />
            </FormField>
            <FormField id="gateway-dep-admin-key" label={t("gateway.environments.adminKey")} required>
              <Input type="password" value={adminKey} onChange={(event) => setAdminKey(event.target.value)}
                autoComplete="new-password" />
            </FormField>
            <FormField id="gateway-dep-viewer-key" label={t("gateway.environments.viewerKey")} required>
              <Input type="password" value={viewerKey} onChange={(event) => setViewerKey(event.target.value)}
                autoComplete="new-password" />
            </FormField>
            <p className="f-field__hint">{t("gateway.environments.keysHint")}</p>
          </>
        ) : null}

        <FormField id="gateway-dep-sort" label={t("gateway.environments.sortOrder")}>
          <Input type="number" value={sortOrder}
            onChange={(event) => setSortOrder(Number(event.target.value) || 0)} />
        </FormField>
      </div>
      {error && !fieldError(error, "name") && !fieldError(error, "adminUrl") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
