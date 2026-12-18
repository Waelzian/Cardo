import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, gatewayGrantsApi, workspacesApi, type GatewayGrantSummary } from "@/panel/api";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = { deploymentId: string; deploymentName: string; onClose: () => void };

function splitTokens(text: string): string[] {
  return text.split(/[\s,]+/).map((s) => s.trim()).filter(Boolean);
}

export function DeploymentGrantsDialog({ deploymentId, deploymentName, onClose }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [environmentId, setEnvironmentId] = useState("");
  const [hostnames, setHostnames] = useState("*");
  const [pathPrefixes, setPathPrefixes] = useState("");
  const [allowStreamRoutes, setAllowStreamRoutes] = useState(false);
  const [allowNativeResources, setAllowNativeResources] = useState(false);

  const grants = useQuery({
    queryKey: ["gateway-grants", deploymentId],
    queryFn: () => gatewayGrantsApi.list(deploymentId),
  });

  const envOptions = useQuery({
    queryKey: ["workspaces", "all-environments"],
    queryFn: async () => {
      const projects = await workspacesApi.listProjects();
      const lists = await Promise.all(projects.map((p) => workspacesApi.listEnvironments(p.id)));
      return lists.flat();
    },
  });

  const invalidate = () => {
    void queryClient.invalidateQueries({ queryKey: ["gateway-grants", deploymentId] });
    void queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    void queryClient.invalidateQueries({ queryKey: ["gateway-registry"] });
  };

  const upsert = useMutation({
    mutationFn: () => {
      const prefixes = splitTokens(pathPrefixes);
      return gatewayGrantsApi.upsert(deploymentId, environmentId, {
        allowedHostnames: splitTokens(hostnames).length > 0 ? splitTokens(hostnames) : ["*"],
        allowedPathPrefixes: prefixes.length > 0 ? prefixes : null,
        allowStreamRoutes,
        allowNativeResources,
      });
    },
    onSuccess: () => {
      notify("success", t("gateway.grants.saved"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: (envId: string) => gatewayGrantsApi.remove(deploymentId, envId),
    onSuccess: () => {
      notify("success", t("gateway.grants.removed"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  function fillFromRow(row: GatewayGrantSummary) {
    setEnvironmentId(row.environmentId);
    setHostnames(row.allowedHostnames.join(", "));
    setPathPrefixes(row.allowedPathPrefixes.join(", "));
    setAllowStreamRoutes(row.allowStreamRoutes);
    setAllowNativeResources(row.allowNativeResources);
  }

  const columns: ResourceColumn<GatewayGrantSummary>[] = [
    {
      key: "environment",
      label: t("gateway.grants.environment"),
      rowHeader: true,
      cell: (row) => (
        <div>
          <strong>{row.projectName} / {row.environmentName}</strong>
          <div className="f-field__hint">{row.environmentTier}</div>
        </div>
      ),
    },
    {
      key: "scope",
      label: t("gateway.grants.hostnames"),
      cell: (row) => (
        <div>
          <div><code>{row.allowedHostnames.join(", ") || "*"}</code></div>
          <div className="f-field__hint">
            {row.allowedPathPrefixes.length > 0 ? row.allowedPathPrefixes.join(", ") : t("gateway.grants.unrestricted")}
          </div>
        </div>
      ),
    },
    {
      key: "capabilities",
      label: t("gateway.grants.permissions"),
      cell: (row) => (
        <div style={{ display: "flex", gap: "var(--c-space-2)", flexWrap: "wrap" }}>
          <StatusBadge tone={row.allowStreamRoutes ? "info" : "neutral"}>Stream</StatusBadge>
          <StatusBadge tone={row.allowNativeResources ? "warning" : "neutral"}>Native</StatusBadge>
        </div>
      ),
    },
    {
      key: "actions",
      label: t("common.actions"),
      cell: (row) => (
        <div style={{ display: "flex", gap: "var(--c-space-2)" }}>
          <Button size="small" variant="quiet" onClick={() => fillFromRow(row)}>{t("common.edit")}</Button>
          <Button size="small" variant="danger" disabled={remove.isPending} onClick={() => remove.mutate(row.environmentId)}>
            {t("common.delete")}
          </Button>
        </div>
      ),
    },
  ];

  return (
    <Modal
      title={t("gateway.grants.title", { name: deploymentName })}
      description={t("gateway.grants.subtitle")}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-form-grid" style={{ marginBlockEnd: "var(--c-space-4)" }}>
        <FormField id="grant-env" label={t("gateway.grants.environment")}>
          <Select value={environmentId} onChange={(e) => setEnvironmentId(e.target.value)}>
            <option value="">—</option>
            {(envOptions.data ?? []).map((env) => (
              <option key={env.id} value={env.id}>{env.projectName} / {env.name} ({env.tier})</option>
            ))}
          </Select>
        </FormField>

        <FormField id="grant-hosts" label={t("gateway.grants.hostnames")}>
          <Input value={hostnames} onChange={(e) => setHostnames(e.target.value)} placeholder="*.example.com" />
        </FormField>

        <FormField id="grant-paths" label={t("gateway.grants.pathPrefixes")}>
          <Input value={pathPrefixes} onChange={(e) => setPathPrefixes(e.target.value)} placeholder="/api, /auth" />
        </FormField>

        <div style={{ display: "flex", gap: "var(--c-space-4)", alignItems: "center", flexWrap: "wrap" }}>
          <label style={{ display: "flex", alignItems: "center", gap: "var(--c-space-2)" }}>
            <Checkbox checked={allowStreamRoutes} onChange={(e) => setAllowStreamRoutes(e.target.checked)} />
            <span>{t("gateway.grants.allowStream")}</span>
          </label>
          <label style={{ display: "flex", alignItems: "center", gap: "var(--c-space-2)" }}>
            <Checkbox checked={allowNativeResources} onChange={(e) => setAllowNativeResources(e.target.checked)} />
            <span>{t("gateway.grants.allowNative")}</span>
          </label>
          <Button
            variant="primary"
            busy={upsert.isPending}
            disabled={!environmentId || upsert.isPending}
            onClick={() => upsert.mutate()}
          >
            {t("gateway.grants.save")}
          </Button>
        </div>
      </div>

      {grants.isLoading ? (
        <TableSkeleton label={t("common.loading")} rows={3} />
      ) : (grants.data ?? []).length === 0 ? (
        <EmptyState title={t("gateway.grants.manage")} description={t("gateway.grants.empty")} />
      ) : (
        <ResourceTable
          caption={t("gateway.grants.manage")}
          rows={grants.data ?? []}
          rowKey={(row) => row.id}
          columns={columns}
        />
      )}
    </Modal>
  );
}
