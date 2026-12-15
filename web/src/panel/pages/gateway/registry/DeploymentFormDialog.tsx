import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage, fieldError, serversApi } from "@/panel/api";
import type { DeploymentSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { DeploymentCreateFields } from "./DeploymentCreateFields";
import { DeploymentReconcileFields } from "./DeploymentReconcileFields";
import { isValidDataPlaneUrl, parseCoordinates } from "./deploymentFormModel";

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
  const [kind, setKind] = useState<"managed" | "external">("managed");
  const [certificatePush, setCertificatePush] = useState(true);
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

  const dataPlaneValid = isValidDataPlaneUrl(dataPlaneUrl);
  const {
    valid: coordinatesValid,
    longitude: longitudeValue,
    latitude: latitudeValue,
  } = parseCoordinates(longitude, latitude);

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
          <DeploymentCreateFields
            kind={kind}
            onKind={(next) => {
              setKind(next);
              setCertificatePush(next === "managed");
            }}
            certificatePush={certificatePush}
            onCertificatePush={setCertificatePush}
            cardoAuthVersion={cardoAuthVersion}
            onCardoAuthVersion={setCardoAuthVersion}
            adminKey={adminKey}
            onAdminKey={setAdminKey}
            viewerKey={viewerKey}
            onViewerKey={setViewerKey}
          />
        ) : null}

        <FormField id="gateway-dep-sort" label={t("gateway.environments.sortOrder")}>
          <Input type="number" value={sortOrder}
            onChange={(event) => setSortOrder(Number(event.target.value) || 0)} />
        </FormField>

        {editing && deployment ? (
          <DeploymentReconcileFields
            deployment={deployment}
            autoReconcile={autoReconcile}
            onAutoReconcile={setAutoReconcile}
            autoReconcileCooldown={autoReconcileCooldown}
            onAutoReconcileCooldown={setAutoReconcileCooldown}
          />
        ) : null}
      </div>
      {error && !fieldError(error, "name") && !fieldError(error, "adminUrl") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
