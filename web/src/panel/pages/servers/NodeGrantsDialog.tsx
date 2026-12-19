import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, nodeGrantsApi, workspacesApi, type NodeGrantSummary } from "@/panel/api";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { parseBindPaths, parseQuotaInput, tierLabelKey } from "./nodeGrantsFormat";

type Props = { nodeId: string; nodeName: string; onClose: () => void };

export function NodeGrantsDialog({ nodeId, nodeName, onClose }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [environmentId, setEnvironmentId] = useState("");
  const [allowHostNetwork, setAllowHostNetwork] = useState(false);
  const [allowProcessApps, setAllowProcessApps] = useState(false);
  const [bindPaths, setBindPaths] = useState("");
  const [maxDeployments, setMaxDeployments] = useState("");
  const [maxCpuCores, setMaxCpuCores] = useState("");
  const [maxMemoryMiB, setMaxMemoryMiB] = useState("");

  const grants = useQuery({
    queryKey: ["server-grants", nodeId],
    queryFn: () => nodeGrantsApi.list(nodeId),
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
    void queryClient.invalidateQueries({ queryKey: ["server-grants", nodeId] });
  };

  const quotaDeployments = parseQuotaInput(maxDeployments, "int");
  const quotaCpu = parseQuotaInput(maxCpuCores, "float");
  const quotaMemory = parseQuotaInput(maxMemoryMiB, "int");
  const quotasValid = !quotaDeployments.error && !quotaCpu.error && !quotaMemory.error;

  const upsert = useMutation({
    mutationFn: () => {
      const memMiB = quotaMemory.value;
      return nodeGrantsApi.upsert(nodeId, environmentId, {
        allowHostNetwork,
        allowProcessApps,
        allowedBindPaths: parseBindPaths(bindPaths),
        maxDeployments: quotaDeployments.value,
        maxCpuCores: quotaCpu.value,
        maxMemoryBytes: memMiB === null ? null : memMiB * 1024 * 1024,
      });
    },
    onSuccess: () => {
      notify("success", t("servers.grants.saved"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: (envId: string) => nodeGrantsApi.remove(nodeId, envId),
    onSuccess: () => {
      notify("success", t("servers.grants.removed"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  function fillFromRow(row: NodeGrantSummary) {
    setEnvironmentId(row.environmentId);
    setAllowHostNetwork(row.allowHostNetwork);
    setAllowProcessApps(row.allowProcessApps);
    setBindPaths(row.allowedBindPaths.join(", "));
    setMaxDeployments(row.maxDeployments != null ? String(row.maxDeployments) : "");
    setMaxCpuCores(row.maxCpuCores != null ? String(row.maxCpuCores) : "");
    setMaxMemoryMiB(row.maxMemoryBytes != null ? String(Math.round(row.maxMemoryBytes / (1024 * 1024))) : "");
  }

  function tierLabel(tier: string): string {
    const key = tierLabelKey(tier);
    return key ? t(key) : tier;
  }

  const columns: ResourceColumn<NodeGrantSummary>[] = [
    {
      key: "environment",
      label: t("gateway.grants.environment"),
      rowHeader: true,
      cell: (row) => (
        <div>
          <strong>{row.projectName} / {row.environmentName}</strong>
          <div className="f-field__hint">{tierLabel(row.environmentTier)}</div>
        </div>
      ),
    },
    {
      key: "sandbox",
      label: t("servers.grants.sandbox"),
      cell: (row) => (
        <div className="servers-grants-sandbox">
          <div className="servers-grants-badges">
            {row.allowHostNetwork ? (
              <StatusBadge tone="warning">{t("servers.grants.allowHostNet")}</StatusBadge>
            ) : null}
            {row.allowProcessApps ? (
              <StatusBadge tone="warning">{t("servers.grants.allowProcess")}</StatusBadge>
            ) : null}
          </div>
          <div className="f-field__hint">
            {row.allowedBindPaths.length > 0 ? row.allowedBindPaths.join(", ") : t("servers.grants.noBinds")}
          </div>
        </div>
      ),
    },
    {
      key: "quota",
      label: t("servers.grants.quotas"),
      cell: (row) => (
        <div className="f-field__hint servers-mono">
          {row.maxDeployments ?? "∞"} {t("nav.apps")} · {row.maxCpuCores ?? "∞"} CPU ·{" "}
          {row.maxMemoryBytes != null ? `${Math.round(row.maxMemoryBytes / (1024 * 1024))} MiB` : "∞"}
        </div>
      ),
    },
    {
      key: "actions",
      label: t("common.actions"),
      cell: (row) => (
        <div className="workspace-inline-actions">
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
      title={t("servers.grants.title", { name: nodeName })}
      description={t("servers.grants.subtitle")}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-form-grid servers-grants-grid">
        <FormField id="node-grant-env" label={t("gateway.grants.environment")}>
          <Select value={environmentId} onChange={(e) => setEnvironmentId(e.target.value)}>
            <option value="">—</option>
            {(envOptions.data ?? []).map((env) => (
              <option key={env.id} value={env.id}>{env.projectName} / {env.name} ({tierLabel(env.tier)})</option>
            ))}
          </Select>
        </FormField>

        <FormField id="node-grant-binds" label={t("servers.grants.bindPaths")}>
          <Input value={bindPaths} onChange={(e) => setBindPaths(e.target.value)} placeholder="/srv/app-data" />
        </FormField>

        <FormField
          id="node-grant-apps"
          label={t("servers.grants.maxDeployments")}
          error={quotaDeployments.error ? t("servers.grants.invalidInteger") : undefined}
        >
          <Input value={maxDeployments} onChange={(e) => setMaxDeployments(e.target.value)} placeholder="10" />
        </FormField>

        <FormField
          id="node-grant-cpu"
          label={t("servers.grants.maxCpu")}
          error={quotaCpu.error ? t("servers.grants.invalidNumber") : undefined}
        >
          <Input value={maxCpuCores} onChange={(e) => setMaxCpuCores(e.target.value)} placeholder="4" />
        </FormField>

        <FormField
          id="node-grant-mem"
          label={t("servers.grants.maxMemoryMiB")}
          error={quotaMemory.error ? t("servers.grants.invalidInteger") : undefined}
        >
          <Input value={maxMemoryMiB} onChange={(e) => setMaxMemoryMiB(e.target.value)} placeholder="4096" />
        </FormField>

        <div className="f-span-2 servers-grants-actions">
          <div className="servers-grants-toggles">
            <label className="f-check-option">
              <Checkbox checked={allowHostNetwork} onChange={(e) => setAllowHostNetwork(e.target.checked)} />
              <span>{t("servers.grants.allowHostNet")}</span>
            </label>
            <label className="f-check-option">
              <Checkbox checked={allowProcessApps} onChange={(e) => setAllowProcessApps(e.target.checked)} />
              <span>{t("servers.grants.allowProcess")}</span>
            </label>
          </div>
          <Button
            variant="primary"
            busy={upsert.isPending}
            disabled={!environmentId || upsert.isPending || !quotasValid}
            onClick={() => {
              if (quotasValid) {
                upsert.mutate();
              }
            }}
          >
            {t("servers.grants.save")}
          </Button>
        </div>
      </div>

      {grants.isLoading ? (
        <TableSkeleton label={t("common.loading")} rows={3} />
      ) : (grants.data ?? []).length === 0 ? (
        <EmptyState title={t("servers.grants.manage")} description={t("servers.grants.empty")} />
      ) : (
        <ResourceTable caption={t("servers.grants.manage")} rows={grants.data ?? []} rowKey={(row) => row.id} columns={columns} />
      )}
    </Modal>
  );
}
