import { useMutation, useQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { appsApi, clustersApi, errorMessage, fieldError, serversApi } from "@/panel/api";
import type { Destination } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function DestinationDialog({ clusterId, destination, onClose, onSaved }: {
  clusterId: string;
  destination: Destination | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [host, setHost] = useState(destination?.host ?? "");
  const [port, setPort] = useState(destination?.port ?? 8080);
  const [weight, setWeight] = useState(destination?.weight ?? 1);
  const [enabled, setEnabled] = useState(destination?.enabled ?? true);
  const [quickFill, setQuickFill] = useState("");
  const [error, setError] = useState<unknown>(null);

  // 已部署应用端口 → 上游目的地：省去手工抄 hostPort 与节点地址。
  const deployments = useQuery({
    queryKey: ["app-deployments", "destination-options"],
    queryFn: () => appsApi.deployments.list({ pageSize: 100 }),
    staleTime: 30_000,
    enabled: !destination,
  });
  const servers = useQuery({
    queryKey: ["servers", "destination-options"],
    queryFn: () => serversApi.list({ limit: 100 }),
    staleTime: 60_000,
    retry: false,
    enabled: !destination,
  });
  const quickOptions = useMemo(() => {
    const byId = new Map((servers.data?.items ?? []).map((item) => [item.id, item]));
    return (deployments.data?.items ?? []).flatMap((item) => {
      const node = byId.get(item.nodeId);
      const address = node?.privateIp ?? node?.displayAddress ?? "";
      return item.ports.map((port) => ({
        key: `${item.id}:${port.hostPort}:${port.portName}`,
        label: `${item.name} · ${port.portName || port.containerName} :${port.hostPort}`,
        host: address,
        port: port.hostPort,
      }));
    });
  }, [deployments.data, servers.data]);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = { host: host.trim(), port, weight, enabled };
      return destination
        ? clustersApi.updateDestination(destination.id, { ...payload, version: destination.version ?? "" })
        : clustersApi.createDestination(clusterId, payload);
    },
    onSuccess: () => {
      notify("success", t(destination
        ? "gateway.upstreams.destinationUpdated"
        : "gateway.upstreams.destinationCreated"));
      onSaved();
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(destination ? "gateway.upstreams.destinations.title" : "gateway.upstreams.destinations.add")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!host.trim()}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        {!destination && quickOptions.length > 0 ? (
          <FormField
            id="gateway-destination-quick-fill"
            label={t("gateway.upstreams.destinations.quickFill")}
            hint={t("gateway.upstreams.destinations.quickFillHint")}
            className="f-span-2"
          >
            <Select value={quickFill} onChange={(event) => {
              const next = event.target.value;
              setQuickFill(next);
              const option = quickOptions.find((item) => item.key === next);
              if (option) {
                if (option.host) setHost(option.host);
                setPort(option.port);
              }
            }}>
              <option value="">{t("gateway.upstreams.destinations.quickFillNone")}</option>
              {quickOptions.map((item) => (
                <option key={item.key} value={item.key}>{item.label}</option>
              ))}
            </Select>
          </FormField>
        ) : null}

        <FormField id="gateway-destination-host" label={t("gateway.upstreams.destinations.host")}
          required error={fieldError(error, "host")}>
          <Input value={host} onChange={(event) => setHost(event.target.value)}
            placeholder="10.0.0.10" autoFocus />
        </FormField>

        <FormField id="gateway-destination-port" label={t("gateway.upstreams.destinations.port")}>
          <Input type="number" min={1} max={65535} value={port}
            onChange={(event) => setPort(Number(event.target.value))} />
        </FormField>

        <FormField id="gateway-destination-weight" label={t("gateway.upstreams.destinations.weight")}>
          <Input type="number" min={1} max={1000} value={weight}
            onChange={(event) => setWeight(Number(event.target.value))} />
        </FormField>

        <FormField id="gateway-destination-enabled" label={t("common.enabled")}>
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>
      </div>
    </Modal>
  );
}
