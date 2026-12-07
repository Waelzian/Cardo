import { useMutation, useQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import {
  consumerGroupsApi,
  errorMessage,
  gatewayResourcesApi,
  registryApi,
  serversApi,
} from "@/panel/api";
import type {
  AppDeploymentPortSummary,
  AppDeploymentSummary,
} from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ExposeDraftResult } from "./ExposeDraftResult";
import { createExposeDrafts } from "./exposeDrafts";
import {
  EXPOSE_MODES,
  defaultExposeMode,
  modeUnavailable,
  resolveExposeHost,
  type ExposeMode,
  type ExposeProtection,
} from "./exposeModel";
import "./ExposeToGatewayDialog.css";

export function ExposeToGatewayDialog({ deployment, onClose }: {
  deployment: AppDeploymentSummary;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const ports = deployment.ports;
  const [deploymentId, setDeploymentId] = useState("");
  const [portIndex, setPortIndex] = useState(0);
  const [host, setHost] = useState("");
  const [path, setPath] = useState("/");
  const [mode, setMode] = useState<ExposeMode | null>(null);
  const [protection, setProtection] = useState<ExposeProtection>("anonymous");
  const [resourceIdentifier, setResourceIdentifier] = useState("");
  const [consumerGroupId, setConsumerGroupId] = useState("");
  const [error, setError] = useState<unknown>(null);
  const [done, setDone] = useState(false);
  const port: AppDeploymentPortSummary | null = ports[portIndex] ?? null;

  const gateways = useQuery({
    queryKey: ["gateway-registry", "expose-options"],
    queryFn: () => registryApi.list({ pageSize: 100 }),
    staleTime: 30_000,
  });
  const server = useQuery({
    queryKey: ["server", deployment.nodeId],
    queryFn: () => serversApi.get(deployment.nodeId),
    staleTime: 60_000,
    retry: false,
  });
  const resources = useQuery({
    queryKey: ["gateway-resources"],
    queryFn: gatewayResourcesApi.list,
    staleTime: 60_000,
  });
  const groups = useQuery({
    queryKey: ["gateway-consumer-groups", "expose-options", deploymentId],
    queryFn: () => consumerGroupsApi.list(deploymentId, { pageSize: 100 }),
    enabled: Boolean(deploymentId),
    staleTime: 30_000,
  });

  const selectedGateway = (gateways.data?.items ?? []).find((item) => item.id === deploymentId) ?? null;
  const resolvedMode = mode ?? defaultExposeMode(selectedGateway?.hostNodeId ?? null, deployment.nodeId, server.data ?? null);
  const upstreamHost = resolveExposeHost(resolvedMode, server.data ?? null);
  const identityMode: "cardo" | "native" | "hybrid" | null = selectedGateway?.identityMode ?? null;
  const cardoAvailable = identityMode === "cardo" || identityMode === "hybrid";
  const effectiveProtection = cardoAvailable ? protection : "anonymous";
  const applicationName = deployment.name;

  const resourceOptions = (resources.data ?? []).filter((item) => item.enabled);
  const groupOptions = (groups.data?.items ?? []).filter((item) => item.enabled);
  const modeMissing = EXPOSE_MODES.filter((item) => modeUnavailable(item, server.data ?? null));

  const disabled = useMemo(() => {
    if (!deploymentId || !port || !upstreamHost) return true;
    if (effectiveProtection === "bearer" && !resourceIdentifier) return true;
    if (effectiveProtection === "api_key" && !consumerGroupId) return true;
    return false;
  }, [deploymentId, port, upstreamHost, effectiveProtection, resourceIdentifier, consumerGroupId]);

  const mutation = useMutation({
    mutationFn: () => {
      if (!port || !upstreamHost) throw new Error("missing port");
      return createExposeDrafts({
        deploymentId,
        applicationName,
        packageName: deployment.packageName,
        nodeName: deployment.nodeName,
        protection: effectiveProtection,
        resourceId: effectiveProtection === "bearer" ? resourceIdentifier : null,
        consumerGroupId,
        upstreamHost,
        port,
        host,
        path,
        upstreamDescription: t("apps.expose.upstreamDescription", { name: deployment.name }),
      });
    },
    onSuccess: () => setDone(true),
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  if (done) {
    return <ExposeDraftResult deploymentId={deploymentId} onClose={onClose} />;
  }

  return (
    <Modal
      title={t("apps.expose.title")}
      description={t("apps.expose.subtitle", { name: deployment.name })}
      wide
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={mutation.isPending} disabled={disabled}
            onClick={() => mutation.mutate()}>
            {mutation.isPending ? t("common.saving") : t("apps.expose.submit")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="expose-gateway" label={t("apps.expose.gateway")} required>
          <Select value={deploymentId} onChange={(event) => {
            setDeploymentId(event.target.value);
            setMode(null);
          }}>
            <option value="">{t("apps.expose.gatewayNone")}</option>
            {(gateways.data?.items ?? []).map((item) => (
              <option key={item.id} value={item.id}>
                {item.name}{item.hostNodeName ? ` · ${item.hostNodeName}` : ""}
              </option>
            ))}
          </Select>
        </FormField>

        <FormField id="expose-port" label={t("apps.expose.port")} required
          hint={ports.length === 0 ? t("apps.expose.noPorts") : undefined}>
          <Select value={String(portIndex)} disabled={ports.length === 0}
            onChange={(event) => setPortIndex(Number(event.target.value))}>
            {ports.map((item, index) => (
              <option key={`${item.containerName}-${item.portName}`} value={index}>
                {item.containerName}/{item.portName} · {item.hostPort}→{item.containerPort}/{item.protocol}
              </option>
            ))}
          </Select>
        </FormField>

        <div className="expose-pair">
          <FormField id="expose-host" label={t("apps.expose.host")} hint={t("apps.expose.hostHint")}>
            <Input value={host} placeholder="app.example.com"
              onChange={(event) => setHost(event.target.value)} />
          </FormField>
          <FormField id="expose-path" label={t("apps.expose.path")} hint={t("apps.expose.pathHint")}>
            <Input value={path} placeholder="/"
              onChange={(event) => setPath(event.target.value)} />
          </FormField>
        </div>

        <fieldset className="expose-modes">
          <legend>{t("apps.expose.mode")}</legend>
          {EXPOSE_MODES.map((item) => {
            const missing = modeUnavailable(item, server.data ?? null);
            return (
              <label key={item} className={`expose-mode${resolvedMode === item ? " expose-mode--active" : ""}`}>
                <input type="radio" name="expose-mode" value={item}
                  checked={resolvedMode === item}
                  disabled={missing}
                  onChange={() => setMode(item)} />
                <span className="expose-mode__body">
                  <b>{t(`apps.expose.mode.${item}`)}</b>
                  <small>{t(`apps.expose.modeHint.${item}`)}</small>
                  <code className="mono">
                    {resolveExposeHost(item, server.data ?? null) ?? "—"}
                    {port ? `:${port.hostPort}` : ""}
                  </code>
                </span>
              </label>
            );
          })}
        </fieldset>

        {!selectedGateway ? (
          <p className="f-field__hint">{t("apps.expose.pickGatewayHint")}</p>
        ) : modeMissing.includes(resolvedMode) ? (
          <p className="expose-warning" role="note">{t("apps.expose.modeMissing")}</p>
        ) : null}
        {resolvedMode === "same-host" ? (
          <p className="f-field__hint">{t("apps.expose.sameHostHint")}</p>
        ) : null}
        {resolvedMode === "public" ? (
          <p className="expose-warning" role="note">{t("apps.expose.publicWarning")}</p>
        ) : null}

        <FormField id="expose-protection" label={t("apps.expose.protection")}
          hint={cardoAvailable ? undefined : t("apps.expose.protectionNativeHint")}>
          <Select value={effectiveProtection} disabled={!cardoAvailable}
            onChange={(event) => setProtection(event.target.value as ExposeProtection)}>
            <option value="anonymous">{t("apps.expose.protection.public")}</option>
            <option value="bearer">{t("apps.expose.protection.bearer")}</option>
            <option value="api_key">{t("apps.expose.protection.apiKey")}</option>
          </Select>
        </FormField>

        {effectiveProtection === "bearer" ? (
          <FormField id="expose-resource" label={t("apps.expose.resource")} required
            hint={resourceOptions.length === 0 ? t("apps.expose.noResources") : undefined}>
            <Select value={resourceIdentifier}
              onChange={(event) => setResourceIdentifier(event.target.value)}>
              <option value="">{t("common.select")}</option>
              {resourceOptions.map((item) => (
                <option key={item.identifier} value={item.identifier}>{item.displayName}</option>
              ))}
            </Select>
          </FormField>
        ) : null}

        {effectiveProtection === "api_key" ? (
          <FormField id="expose-group" label={t("apps.expose.consumerGroup")} required
            hint={groupOptions.length === 0 ? t("apps.expose.noGroups") : undefined}>
            <Select value={consumerGroupId}
              onChange={(event) => setConsumerGroupId(event.target.value)}>
              <option value="">{t("common.select")}</option>
              {groupOptions.map((item) => (
                <option key={item.id} value={item.id}>{item.name}</option>
              ))}
            </Select>
          </FormField>
        ) : null}

        {error ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}
      </div>
    </Modal>
  );
}
