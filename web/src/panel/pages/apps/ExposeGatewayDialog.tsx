import { useMutation, useQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import "./ExposeToGatewayDialog.css";
import { ExposeGatewayResult } from "./ExposeGatewayResult";
import { ExposeNetworkPicker } from "./ExposeNetworkPicker";
import { appsApi, consumerGroupsApi, errorMessage, gatewayResourcesApi, registryApi, serversApi } from "@/panel/api";
import type { GatewayExposureResult } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { defaultExposeMode, resolveExposeHost, type ExposeMode } from "./exposeModel";

export type ExposePort = {
  hostPort: number;
  containerPort: number;
  protocol: string;
  label?: string;
};

export type ExposeSource = {
  sourceType: "node" | "container" | "deployment";
  sourceId: string;
  applicationName: string;
  serverId: string | null;
  ports: ExposePort[];
};

type AuthMode = "public" | "login" | "role" | "api_key";

/** 一键暴露：创建应用/上游/路由并尽力立即发布；失败时保留草稿并回显警告。 */
export function ExposeGatewayDialog({ source, onClose }: { source: ExposeSource; onClose: () => void }) {
  const { t } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const [gatewayId, setGatewayId] = useState("");
  const [portIndex, setPortIndex] = useState(0);
  const [protocol, setProtocol] = useState<"http" | "tcp" | "udp">(
    source.ports[0]?.protocol === "udp" ? "udp" : "http",
  );
  const [networkMode, setNetworkMode] = useState<ExposeMode | null>(null);
  const [customHost, setCustomHost] = useState("");
  const [domain, setDomain] = useState("");
  const [path, setPath] = useState("/");
  const [listenPort, setListenPort] = useState(String(source.ports[0]?.hostPort ?? ""));
  const [authMode, setAuthMode] = useState<AuthMode>("public");
  const [resourceIdentifier, setResourceIdentifier] = useState("");
  const [consumerGroupId, setConsumerGroupId] = useState("");
  const [roleScopes, setRoleScopes] = useState("");
  const [result, setResult] = useState<GatewayExposureResult | null>(null);
  const [error, setError] = useState<unknown>(null);

  const port = source.ports[portIndex] ?? null;

  const gateways = useQuery({
    queryKey: ["gateway-registry", "expose"],
    queryFn: () => registryApi.list({ pageSize: 100 }),
    staleTime: 30_000,
  });
  const server = useQuery({
    queryKey: ["server", source.serverId],
    queryFn: () => serversApi.get(source.serverId!),
    enabled: Boolean(source.serverId),
    staleTime: 60_000,
    retry: false,
  });
  const resources = useQuery({
    queryKey: ["gateway-resources"],
    queryFn: gatewayResourcesApi.list,
    staleTime: 60_000,
  });
  const groups = useQuery({
    queryKey: ["gateway-consumer-groups", "expose", gatewayId],
    queryFn: () => consumerGroupsApi.list(gatewayId, { pageSize: 100 }),
    enabled: Boolean(gatewayId),
    staleTime: 30_000,
  });

  const selected = (gateways.data?.items ?? []).find((item) => item.id === gatewayId) ?? null;
  const resolvedMode = networkMode ?? defaultExposeMode(selected?.hostNodeId ?? null, source.serverId ?? "", server.data ?? null);
  const upstreamHost = resolvedMode === "custom"
    ? customHost.trim() || null
    : resolveExposeHost(resolvedMode, server.data ?? null);
  const l4 = protocol === "tcp" || protocol === "udp";

  const disabled = useMemo(() => {
    if (!gatewayId || !port || !upstreamHost) return true;
    if (l4 && (!listenPort || Number(listenPort) < 1)) return true;
    if (authMode !== "public" && authMode !== "api_key" && !resourceIdentifier) return true;
    if (authMode === "api_key" && !consumerGroupId) return true;
    return false;
  }, [gatewayId, port, upstreamHost, l4, listenPort, authMode, resourceIdentifier, consumerGroupId]);

  const mutation = useMutation({
    mutationFn: () => appsApi.exposures.create({
      gatewayDeploymentId: gatewayId,
      applicationName: source.applicationName,
      networkMode: resolvedMode,
      targetPort: port!.hostPort,
      protocol,
      serverId: source.serverId,
      upstreamHost: resolvedMode === "custom" ? customHost.trim() : null,
      domain: domain.trim() || null,
      pathPrefix: path,
      authMode,
      resourceIdentifier: authMode === "public" || authMode === "api_key" ? null : resourceIdentifier,
      consumerGroupId: authMode === "api_key" ? consumerGroupId : null,
      roleScopes: authMode === "role" ? roleScopes : null,
      listenPort: l4 ? Number(listenPort) : null,
      sourceType: source.sourceType,
      sourceId: source.sourceId,
    }),
    onSuccess: (value) => {
      setResult(value);
      if (value.published) {
        notify("success", t("expose.published"));
      } else {
        notify("info", t("expose.draftOnly"));
      }
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  if (result) {
    return (
      <ExposeGatewayResult result={result} onClose={onClose}
        onOpenRoute={() => {
          onClose();
          navigate(`/gateway/routes?dep=${result.gatewayDeploymentId}&routeId=${result.routeId}`);
        }} />
    );
  }

  return (
    <Modal
      title={t("expose.title")}
      description={t("expose.subtitle", { name: source.applicationName })}
      wide
      onClose={onClose}
      footer={(
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={mutation.isPending} disabled={disabled}
            onClick={() => mutation.mutate()}>
            {mutation.isPending ? t("common.saving") : t("expose.submit")}
          </Button>
        </>
      )}
    >
      <div className="f-stack">
        <FormField id="expose-gateway" label={t("expose.gateway")} required>
          <Select value={gatewayId} onChange={(event) => setGatewayId(event.target.value)}>
            <option value="">{t("expose.gatewayNone")}</option>
            {(gateways.data?.items ?? []).map((item) => (
              <option key={item.id} value={item.id}>
                {item.name}{item.hostNodeName ? ` · ${item.hostNodeName}` : ""}
              </option>
            ))}
          </Select>
        </FormField>

        <div className="expose-pair">
          <FormField id="expose-port" label={t("expose.port")} required
            hint={source.ports.length === 0 ? t("expose.noPorts") : undefined}>
            <Select value={String(portIndex)} disabled={source.ports.length === 0}
              onChange={(event) => {
                const index = Number(event.target.value);
                setPortIndex(index);
                setListenPort(String(source.ports[index]?.hostPort ?? ""));
              }}>
              {source.ports.map((item, index) => (
                <option key={`${item.hostPort}-${item.containerPort}-${index}`} value={index}>
                  {item.label ? `${item.label} · ` : ""}{item.hostPort}→{item.containerPort}/{item.protocol}
                </option>
              ))}
            </Select>
          </FormField>

          <FormField id="expose-protocol" label={t("expose.protocol")} required>
            <Select value={protocol} onChange={(event) => setProtocol(event.target.value as typeof protocol)}>
              <option value="http">HTTP</option>
              <option value="tcp">TCP</option>
              <option value="udp">UDP</option>
            </Select>
          </FormField>
        </div>

        <ExposeNetworkPicker
          server={server.data ?? null}
          mode={resolvedMode}
          customHost={customHost}
          onMode={setNetworkMode}
          onCustomHost={setCustomHost}
        />

        <div className="expose-pair">
          <FormField id="expose-domain" label={t("expose.domain")} hint={t("expose.domainHint")}>
            <Input value={domain} placeholder="app.example.com" onChange={(event) => setDomain(event.target.value)} />
          </FormField>
          {l4 ? (
            <FormField id="expose-listen" label={t("expose.listenPort")} required>
              <Input value={listenPort} inputMode="numeric"
                onChange={(event) => setListenPort(event.target.value.replace(/[^0-9]/g, ""))} />
            </FormField>
          ) : (
            <FormField id="expose-path" label={t("expose.path")}>
              <Input value={path} placeholder="/" onChange={(event) => setPath(event.target.value)} />
            </FormField>
          )}
        </div>

        <FormField id="expose-auth" label={t("expose.auth")}>
          <Select value={authMode} onChange={(event) => setAuthMode(event.target.value as AuthMode)}>
            <option value="public">{t("expose.auth.public")}</option>
            <option value="login">{t("expose.auth.login")}</option>
            <option value="role">{t("expose.auth.role")}</option>
            <option value="api_key">{t("expose.auth.apiKey")}</option>
          </Select>
        </FormField>

        {authMode === "login" || authMode === "role" ? (
          <FormField id="expose-resource" label={t("expose.resource")} required
            hint={(resources.data ?? []).length === 0 ? t("expose.noResources") : undefined}>
            <Select value={resourceIdentifier} onChange={(event) => setResourceIdentifier(event.target.value)}>
              <option value="">{t("common.select")}</option>
              {(resources.data ?? []).filter((item) => item.enabled).map((item) => (
                <option key={item.identifier} value={item.identifier}>{item.displayName}</option>
              ))}
            </Select>
          </FormField>
        ) : null}

        {authMode === "role" ? (
          <FormField id="expose-scopes" label={t("expose.scopes")} hint={t("expose.scopesHint")}>
            <Input value={roleScopes} placeholder="orders:read, orders:write"
              onChange={(event) => setRoleScopes(event.target.value)} />
          </FormField>
        ) : null}

        {authMode === "api_key" ? (
          <FormField id="expose-group" label={t("expose.consumerGroup")} required>
            <Select value={consumerGroupId} onChange={(event) => setConsumerGroupId(event.target.value)}>
              <option value="">{t("common.select")}</option>
              {(groups.data?.items ?? []).filter((item) => item.enabled).map((item) => (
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
