import { request } from "@/shared/api/http";
import type {
  DeploymentPluginCatalog,
  PluginCatalog,
  PluginOverride,
  PluginOverrideList,
  PluginPack,
  PluginPackList,
  PluginPackVersion,
  PluginSchema,
  PluginSigningKey,
  PluginInstallation,
  PluginInstallationStep,
  UnsafePluginStatus,
} from "@/shared/api/types";

export const pluginCatalogApi = {
  /** Typed catalog bundled with the control panel (no deployment probe needed). */
  get: () => request<PluginCatalog>("/api/gateway/plugin-catalog"),
  deployment: (deploymentId: string) =>
    request<DeploymentPluginCatalog>(
      `/api/gateway/deployments/${deploymentId}/plugin-catalog`,
    ),
  schemas: (deploymentId: string) =>
    request<PluginSchema[]>(`/api/gateway/deployments/${deploymentId}/plugin-schemas`),
};

export const pluginPacksApi = {
  list: () => request<PluginPackList>("/api/gateway/plugin-packs"),
  get: (id: string) => request<PluginPack>(`/api/gateway/plugin-packs/${id}`),
  upload: (file: File, packId?: string) => {
    const form = new FormData();
    form.append("file", file);
    if (packId) form.append("packId", packId);
    return request<PluginPackVersion>("/api/gateway/plugin-packs/upload", {
      method: "POST",
      body: form,
    });
  },
  versions: (id: string) =>
    request<{ packId: string; name: string; items: PluginPackVersion[] }>(
      `/api/gateway/plugin-packs/${id}/versions`,
    ),
  approveVersion: (id: string, versionId: string) =>
    request<PluginPackVersion>(
      `/api/gateway/plugin-packs/${id}/versions/${versionId}/approve`,
      { method: "POST" },
    ),
  revokeVersion: (id: string, versionId: string) =>
    request<PluginPackVersion>(
      `/api/gateway/plugin-packs/${id}/versions/${versionId}/revoke`,
      { method: "POST" },
    ),
  removeVersion: (id: string, versionId: string) =>
    request<void>(`/api/gateway/plugin-packs/${id}/versions/${versionId}`, {
      method: "DELETE",
    }),
  archiveUrl: (id: string, versionId: string) =>
    `/api/gateway/plugin-packs/${id}/versions/${versionId}/archive`,
  bundleUrl: (id: string, versionId: string, deploymentId: string) =>
    `/api/gateway/plugin-packs/${id}/versions/${versionId}/bundle?deploymentId=${deploymentId}`,
  create: (payload: Record<string, unknown>) =>
    request<PluginPack>("/api/gateway/plugin-packs", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: Record<string, unknown>) =>
    request<PluginPack>(`/api/gateway/plugin-packs/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/gateway/plugin-packs/${id}`, { method: "DELETE" }),
  import: (manifest: string, replace: boolean) =>
    request<PluginPack>("/api/gateway/plugin-packs/import", {
      method: "POST",
      body: JSON.stringify({ manifest, replace }),
    }),
};

export const pluginOverridesApi = {
  list: (deploymentId: string) =>
    request<PluginOverrideList>(`/api/gateway/deployments/${deploymentId}/plugins/overrides`),
  upsert: (deploymentId: string, plugin: string, payload: Record<string, unknown>) =>
    request<PluginOverride>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/override`,
      { method: "PUT", body: JSON.stringify(payload) },
    ),
  remove: (deploymentId: string, plugin: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/override`,
      { method: "DELETE" },
    ),
  enable: (deploymentId: string, plugin: string) =>
    request<PluginOverride>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/enable`,
      { method: "POST" },
    ),
  disable: (deploymentId: string, plugin: string) =>
    request<PluginOverride>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/disable`,
      { method: "POST" },
    ),
};

export const unsafePluginsApi = {
  get: (deploymentId: string) =>
    request<UnsafePluginStatus>(
      `/api/gateway/deployments/${deploymentId}/unsafe-plugins`,
    ),
  request: (deploymentId: string, note: string | null) =>
    request<unknown>(`/api/gateway/deployments/${deploymentId}/unsafe-plugins/request`, {
      method: "POST",
      body: JSON.stringify({ note }),
    }),
  approve: (deploymentId: string, requestId: string) =>
    request<UnsafePluginStatus>(
      `/api/gateway/deployments/${deploymentId}/unsafe-plugins/approve`,
      { method: "POST", body: JSON.stringify({ requestId }) },
    ),
  disable: (deploymentId: string) =>
    request<UnsafePluginStatus>(
      `/api/gateway/deployments/${deploymentId}/unsafe-plugins/disable`,
      { method: "POST" },
    ),
};

export const pluginSigningKeysApi = {
  list: () => request<{ items: PluginSigningKey[] }>("/api/gateway/plugin-signing-keys"),
  create: (payload: { keyId: string; name: string; publicKey: string }) =>
    request<PluginSigningKey>("/api/gateway/plugin-signing-keys", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  disable: (id: string) =>
    request<void>(`/api/gateway/plugin-signing-keys/${id}`, { method: "DELETE" }),
};

export const pluginInstallationsApi = {
  list: (deploymentId: string) =>
    request<{ deploymentId: string; items: PluginInstallation[] }>(
      `/api/gateway/deployments/${deploymentId}/plugin-installations`,
    ),
  install: (
    deploymentId: string,
    payload: { packId: string; versionId: string; agentIds?: string[]; note?: string | null },
  ) =>
    request<PluginInstallation>(
      `/api/gateway/deployments/${deploymentId}/plugin-installations`,
      { method: "POST", body: JSON.stringify(payload) },
    ),
  uninstall: (deploymentId: string, pluginName: string, note?: string | null) =>
    request<PluginInstallation>(
      `/api/gateway/deployments/${deploymentId}/plugin-installations/uninstall`,
      { method: "POST", body: JSON.stringify({ pluginName, note: note ?? null }) },
    ),
  rollback: (id: string) =>
    request<PluginInstallation>(`/api/gateway/plugin-installations/${id}/rollback`, {
      method: "POST",
    }),
  verify: (id: string) =>
    request<PluginInstallation>(`/api/gateway/plugin-installations/${id}/verify`, {
      method: "POST",
    }),
  retry: (id: string) =>
    request<PluginInstallation>(`/api/gateway/plugin-installations/${id}/retry`, {
      method: "POST",
    }),
  steps: (id: string) =>
    request<PluginInstallationStep[]>(`/api/gateway/plugin-installations/${id}/steps`),
  settings: (deploymentId: string) =>
    request<{ enabled: boolean; installedCount: number }>(
      `/api/gateway/deployments/${deploymentId}/plugin-installations/settings`,
    ),
  updateSettings: (deploymentId: string, enabled: boolean) =>
    request<{ enabled: boolean; installedCount: number }>(
      `/api/gateway/deployments/${deploymentId}/plugin-installations/settings`,
      { method: "PUT", body: JSON.stringify({ enabled }) },
    ),
};
