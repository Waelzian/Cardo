import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage, fieldError, serversApi } from "@/panel/api";
import type { DeploymentSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select, Switch } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 网关实例表单；创建直接调用扁平部署接口。 */
export function DeploymentFormDialog({ deployment, onClose, onSaved }: {
  deployment: DeploymentSummary | null;
  onClose: () => void;
  onSaved: (deployment: DeploymentSummary) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(deployment?.name ?? "");
  const [adminUrl, setAdminUrl] = useState(deployment?.adminUrl ?? "http://127.0.0.1:9180");
  const [dataPlaneUrl, setDataPlaneUrl] = useState(deployment?.dataPlaneUrl ?? "");
  const [regionLabel, setRegionLabel] = useState(deployment?.regionLabel ?? "");
  const [longitude, setLongitude] = useState(deployment?.longitude?.toString() ?? "");
  const [latitude, setLatitude] = useState(deployment?.latitude?.toString() ?? "");
  const [adminKey, setAdminKey] = useState("");
  const [viewerKey, setViewerKey] = useState("");
  const [sortOrder, setSortOrder] = useState(deployment?.sortOrder ?? 0);
  const [autoReconcile, setAutoReconcile] = useState(deployment?.autoReconcileEnabled ?? false);
  const [autoReconcileCooldown, setAutoReconcileCooldown] = useState(
    deployment?.autoReconcileCooldownMinutes ?? 10,
  );
  const [kind, setKind] = useState<"managed" | "external">("external");
  const [certificatePush, setCertificatePush] = useState(false);
  const [cardoAuthVersion, setCardoAuthVersion] = useState("");
  const [hostNodeId, setHostNodeId] = useState(deployment?.hostNodeId ?? "");
  const [error, setError] = useState<unknown>(null);
  const editing = Boolean(deployment);

  // 宿主节点仅在选择器中展示；无 servers.read 权限时静默降级为空列表。
  const servers = useQuery({
    queryKey: ["servers", "gateway-host-options"],
    queryFn: () => serversApi.list({ limit: 100 }),
    staleTime: 60_000,
    retry: false,
  });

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

  const longitudeValue = (() => {
    const text = longitude.trim();
    if (!text) return null;
    const value = Number(text);
    return Number.isFinite(value) ? value : null;
  })();
  const latitudeValue = (() => {
    const text = latitude.trim();
    if (!text) return null;
    const value = Number(text);
    return Number.isFinite(value) ? value : null;
  })();
  const coordinatesValid = (
    (longitude.trim() === "" && latitude.trim() === "")
    || (longitudeValue !== null && latitudeValue !== null
      && longitudeValue >= -180 && longitudeValue <= 180
      && latitudeValue >= -90 && latitudeValue <= 90)
  );

  const mutation = useMutation({
    mutationFn: () => {
      if (deployment) {
        return deploymentsApi.update(deployment.id, {
          name: name.trim(),
          adminUrl: adminUrl.trim(),
          dataPlaneUrl: dataPlaneUrl.trim() || null,
          regionLabel: regionLabel.trim() || null,
          longitude: coordinatesValid ? longitudeValue : null,
          latitude: coordinatesValid ? latitudeValue : null,
          sortOrder,
          autoReconcileEnabled: deployment.kind === "managed" ? autoReconcile : false,
          autoReconcileCooldownMinutes: autoReconcileCooldown,
          version: deployment.version ?? "",
          // 省略表示保持原关联；显式清空需要 clearHostNode。
          hostNodeId: hostNodeId || null,
          clearHostNode: !hostNodeId && Boolean(deployment.hostNodeId),
        });
      }

      const payload = {
        name: name.trim(),
        adminUrl: adminUrl.trim(),
        dataPlaneUrl: dataPlaneUrl.trim() || null,
        regionLabel: regionLabel.trim() || null,
        longitude: coordinatesValid ? longitudeValue : null,
        latitude: coordinatesValid ? latitudeValue : null,
        adminKey: adminKey.trim(),
        viewerKey: viewerKey.trim(),
        sortOrder,
        kind,
        certificatePushEnabled: certificatePush,
        cardoAuthVersion: cardoAuthVersion.trim() || null,
        hostNodeId: hostNodeId || null,
      };

      return deploymentsApi.create(payload);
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
            disabled={!name.trim() || !adminUrl.trim() || !dataPlaneValid || !coordinatesValid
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
        <FormField
          id="gateway-dep-region-label"
          label={t("gateway.environments.regionLabel")}
          hint={t("gateway.environments.regionLabelHint")}
          error={fieldError(error, "regionLabel")}
        >
          <Input value={regionLabel} maxLength={100}
            onChange={(event) => setRegionLabel(event.target.value)}
            placeholder={t("gateway.environments.regionLabelPlaceholder")} />
        </FormField>
        <FormField
          id="gateway-dep-longitude"
          label={t("gateway.environments.longitude")}
          hint={t("gateway.environments.coordinatesHint")}
          error={coordinatesValid ? undefined : t("gateway.environments.coordinatesInvalid")}
        >
          <Input type="number" step="0.0001" min={-180} max={180} value={longitude}
            onChange={(event) => setLongitude(event.target.value)} placeholder="121.4737" />
        </FormField>
        <FormField
          id="gateway-dep-latitude"
          label={t("gateway.environments.latitude")}
          error={coordinatesValid ? fieldError(error, "latitude") : undefined}
        >
          <Input type="number" step="0.0001" min={-90} max={90} value={latitude}
            onChange={(event) => setLatitude(event.target.value)} placeholder="31.2304" />
        </FormField>
        <FormField
          id="gateway-dep-host-node"
          label={t("gateway.environments.hostNode")}
          hint={t("gateway.environments.hostNodeHint")}
        >
          <Select value={hostNodeId}
            onChange={(event) => setHostNodeId(event.target.value)}>
            <option value="">{t("gateway.environments.hostNodeNone")}</option>
            {(servers.data?.items ?? []).map((server) => (
              <option key={server.id} value={server.id}>{server.name}</option>
            ))}
          </Select>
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

        {editing && deployment ? (
          deployment.kind === "managed" ? (
            <>
              <FormField
                id="gateway-dep-auto-reconcile"
                label={t("gateway.deployment.autoReconcile")}
                hint={t("gateway.deployment.autoReconcileHint")}
              >
                <Switch checked={autoReconcile}
                  onChange={(event) => setAutoReconcile(event.target.checked)} />
              </FormField>
              {autoReconcile && (
                <FormField
                  id="gateway-dep-auto-reconcile-cooldown"
                  label={t("gateway.deployment.autoReconcileCooldown")}
                  hint={t("gateway.deployment.autoReconcileCooldownHint")}
                >
                  <Input type="number" min={1} max={1440} value={autoReconcileCooldown}
                    onChange={(event) => setAutoReconcileCooldown(
                      Math.min(1440, Math.max(1, Number(event.target.value) || 10)),
                    )} />
                </FormField>
              )}
            </>
          ) : (
            <p className="f-field__hint">{t("gateway.deployment.autoReconcileExternal")}</p>
          )
        ) : null}
      </div>
      {error && !fieldError(error, "name") && !fieldError(error, "adminUrl") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
