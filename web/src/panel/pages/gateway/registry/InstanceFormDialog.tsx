import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, instancesApi } from "@/panel/api";
import type {
  GatewayAgentMode,
  GatewayEndpoint,
  GatewayEndpointInput,
  GatewayInstance,
  GatewayInstanceRole,
} from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select, Switch } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 实例表单：端点用 admin/metrics/data 三个 URL 输入，提交时拆成端点数组。 */
export function InstanceFormDialog({
  deploymentId,
  instance,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  instance: GatewayInstance | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const editing = Boolean(instance);

  const [name, setName] = useState(instance?.name ?? "default");
  const [role, setRole] = useState<GatewayInstanceRole>(instance?.role ?? "member");
  const [enabled, setEnabled] = useState(instance?.enabled ?? true);
  const [agentMode, setAgentMode] = useState<GatewayAgentMode>(instance?.agentMode ?? "none");
  const [runtimeProvider, setRuntimeProvider] = useState(instance?.runtimeProvider ?? "");
  const [runtimeResourceRef, setRuntimeResourceRef] = useState(instance?.runtimeResourceRef ?? "");
  const [rangeStart, setRangeStart] = useState(instance?.streamPortRangeStart?.toString() ?? "");
  const [rangeEnd, setRangeEnd] = useState(instance?.streamPortRangeEnd?.toString() ?? "");
  const [adminUrl, setAdminUrl] = useState(endpointUrl(instance, "admin"));
  const [metricsUrl, setMetricsUrl] = useState(endpointUrl(instance, "metrics"));
  const [dataPlaneUrl, setDataPlaneUrl] = useState(
    endpointUrl(instance, "https") || endpointUrl(instance, "http"),
  );
  const [error, setError] = useState<unknown>(null);

  const endpoints = (): GatewayEndpointInput[] => {
    const result: GatewayEndpointInput[] = [];
    const admin = parseHttpUrl(adminUrl, "admin");
    if (admin) result.push(admin);
    const metrics = parseHttpUrl(metricsUrl, "metrics");
    if (metrics) result.push(metrics);
    const data = parseHttpUrl(dataPlaneUrl, "http");
    if (data) result.push(data);
    return result;
  };

  const valid =
    Boolean(name.trim())
    && (!enabled || Boolean(parseHttpUrl(adminUrl, "admin")))
    && (!adminUrl.trim() || Boolean(parseHttpUrl(adminUrl, "admin")))
    && (!metricsUrl.trim() || Boolean(parseHttpUrl(metricsUrl, "metrics")))
    && (!dataPlaneUrl.trim() || Boolean(parseHttpUrl(dataPlaneUrl, "http")));

  const mutation = useMutation({
    mutationFn: () => {
      const start = rangeStart.trim() ? Number(rangeStart) : null;
      const end = rangeEnd.trim() ? Number(rangeEnd) : null;
      const payload = {
        name: name.trim(),
        role,
        enabled,
        agentMode,
        runtimeProvider: runtimeProvider.trim() || null,
        runtimeResourceRef: runtimeResourceRef.trim() || null,
        streamPortRangeStart: Number.isFinite(start) ? start : null,
        streamPortRangeEnd: Number.isFinite(end) ? end : null,
        clearStreamPortRange: editing && !rangeStart.trim() && !rangeEnd.trim(),
        endpoints: endpoints(),
      };

      return instance
        ? instancesApi.update(instance.id, payload)
        : instancesApi.create(deploymentId, payload);
    },
    onSuccess: () => {
      notify("success", t(editing ? "gateway.instances.saved" : "gateway.instances.created"));
      onSaved();
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(editing ? "gateway.instances.form.editTitle" : "gateway.instances.form.createTitle")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            onClick={() => mutation.mutate()}
            busy={mutation.isPending}
            disabled={!valid}
          >
            {t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="instance-name" label={t("gateway.instances.form.name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} />
        </FormField>
        <FormField id="instance-role" label={t("gateway.instances.form.role")}>
          <Select value={role} onChange={(event) => setRole(event.target.value as GatewayInstanceRole)}>
            <option value="primary">{t("gateway.instances.role.primary")}</option>
            <option value="member">{t("gateway.instances.role.member")}</option>
          </Select>
        </FormField>
        <FormField id="instance-enabled" label={t("gateway.instances.form.enabled")}>
          <Switch
            id="instance-enabled"
            checked={enabled}
            onChange={(event) => setEnabled(event.target.checked)}
          />
        </FormField>
        <FormField id="instance-agent-mode" label={t("gateway.instances.form.agentMode")}>
          <Select value={agentMode} onChange={(event) => setAgentMode(event.target.value as GatewayAgentMode)}>
            <option value="none">{t("gateway.instances.agentMode.none")}</option>
            <option value="external">{t("gateway.instances.agentMode.external")}</option>
            <option value="sidecar">{t("gateway.instances.agentMode.sidecar")}</option>
          </Select>
        </FormField>
        <FormField id="instance-admin-url" label={t("gateway.instances.form.adminUrl")}
          hint={t("gateway.instances.form.adminUrlHint")}>
          <Input value={adminUrl} onChange={(event) => setAdminUrl(event.target.value)}
            placeholder="http://127.0.0.1:9180" />
        </FormField>
        <FormField id="instance-metrics-url" label={t("gateway.instances.form.metricsUrl")}
          hint={t("gateway.instances.form.metricsUrlHint")}>
          <Input value={metricsUrl} onChange={(event) => setMetricsUrl(event.target.value)}
            placeholder="http://127.0.0.1:9091/apisix/prometheus/metrics" />
        </FormField>
        <FormField id="instance-data-url" label={t("gateway.instances.form.dataPlaneUrl")}>
          <Input value={dataPlaneUrl} onChange={(event) => setDataPlaneUrl(event.target.value)}
            placeholder="https://api.example.com" />
        </FormField>
        <FormField id="instance-runtime-provider" label={t("gateway.instances.form.runtimeProvider")}>
          <Input value={runtimeProvider} onChange={(event) => setRuntimeProvider(event.target.value)}
            placeholder="container.docker" />
        </FormField>
        <FormField id="instance-runtime-ref" label={t("gateway.instances.form.runtimeResourceRef")}>
          <Input value={runtimeResourceRef} onChange={(event) => setRuntimeResourceRef(event.target.value)}
            placeholder="cardo-app-xxxx-apisix" />
        </FormField>
        <FormField id="instance-range-start" label={t("gateway.instances.form.rangeStart")}>
          <Input value={rangeStart} onChange={(event) => setRangeStart(event.target.value)}
            inputMode="numeric" placeholder="9100" />
        </FormField>
        <FormField id="instance-range-end" label={t("gateway.instances.form.rangeEnd")}>
          <Input value={rangeEnd} onChange={(event) => setRangeEnd(event.target.value)}
            inputMode="numeric" placeholder="9199" />
        </FormField>
      </div>
      {error ? <p className="f-task-alert" role="alert">{errorMessage(error)}</p> : null}
    </Modal>
  );
}

function endpointUrl(instance: GatewayInstance | null, role: GatewayEndpoint["role"]): string {
  const endpoint = instance?.endpoints.find((item) => item.role === role);
  if (!endpoint) return "";
  const port = endpoint.port === 80 || endpoint.port === 443 ? "" : `:${endpoint.port}`;
  return `${endpoint.scheme}://${endpoint.host}${port}${endpoint.path || ""}`;
}

function parseHttpUrl(
  value: string,
  role: GatewayEndpoint["role"],
): GatewayEndpointInput | null {
  const text = value.trim();
  if (!text) return null;

  try {
    const url = new URL(text);
    if (url.protocol !== "http:" && url.protocol !== "https:") return null;
    const scheme = url.protocol === "https:" ? "https" : "http";
    const host = url.hostname.replace(/^\[|\]$/g, "");
    const port = url.port ? Number(url.port) : scheme === "https" ? 443 : 80;
    const path = url.pathname === "/" ? "" : url.pathname;
    const resolvedRole = role === "http" && scheme === "https" ? "https" : role;
    const scope = role === "admin" || role === "metrics" ? "internal" : "public";
    return { role: resolvedRole, scheme, host, port, path, scope, enabled: true };
  } catch {
    return null;
  }
}
