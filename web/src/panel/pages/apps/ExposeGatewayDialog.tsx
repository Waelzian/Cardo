import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import "./ExposeToGatewayDialog.css";
import { ExposeGatewayResult } from "./ExposeGatewayResult";
import { ExposeNetworkPicker } from "./ExposeNetworkPicker";
import { appsApi, consumerGroupsApi, errorMessage, gatewayResourcesApi, registryApi, serversApi } from "@/panel/api";
import type { GatewayExposureResult } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ExposeAuthFields, type AuthMode } from "./ExposeAuthFields";
import { ExposeProbeControl } from "./ExposeProbeControl";
import { ExposeTargetFields } from "./ExposeTargetFields";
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

/** 一键暴露：创建应用/上游/路由并尽力立即发布；失败时保留草稿并回显警告。 */
export function ExposeGatewayDialog({ source, onClose }: { source: ExposeSource; onClose: () => void }) {
  const { t } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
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
      void queryClient.invalidateQueries({ queryKey: ["deployment-exposures"] });
      void queryClient.invalidateQueries({ queryKey: ["exposures"] });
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
        <ExposeTargetFields
          gateways={gateways.data?.items ?? []}
          gatewayId={gatewayId}
          onGatewayId={setGatewayId}
          ports={source.ports}
          portIndex={portIndex}
          onPortChange={(index) => {
            setPortIndex(index);
            setListenPort(String(source.ports[index]?.hostPort ?? ""));
          }}
          protocol={protocol}
          onProtocol={setProtocol}
        />

        <ExposeNetworkPicker
          server={server.data ?? null}
          mode={resolvedMode}
          customHost={customHost}
          onMode={setNetworkMode}
          onCustomHost={setCustomHost}
        />

        <ExposeProbeControl
          gatewayId={gatewayId}
          host={upstreamHost}
          port={port?.hostPort ?? null}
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

        <ExposeAuthFields
          authMode={authMode}
          onAuthMode={setAuthMode}
          resourceIdentifier={resourceIdentifier}
          onResourceIdentifier={setResourceIdentifier}
          roleScopes={roleScopes}
          onRoleScopes={setRoleScopes}
          consumerGroupId={consumerGroupId}
          onConsumerGroupId={setConsumerGroupId}
          resources={resources.data ?? []}
          groups={groups.data?.items ?? []}
        />

        {error ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}
      </div>
    </Modal>
  );
}
