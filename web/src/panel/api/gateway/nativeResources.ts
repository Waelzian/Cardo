import { request } from "@/shared/api/http";
import type {
  NativeResource,
  NativeResourceKind,
  NativeResourceList,
  NativeResourceWriteResult,
  NativeResourceSettings,
  ResourcePatchInfo,
  SaveResourcePatchResult,
} from "@/shared/api/types";

export interface CreateNativeResourcePayload {
  kind: NativeResourceKind;
  resourceId: string;
  body: unknown;
  secretFields: string[];
  enabled: boolean;
}

export interface UpdateNativeResourcePayload {
  body: unknown;
  secretFields: string[];
  enabled: boolean;
  version: string;
}

export const nativeResourcesApi = {
  list: (deploymentId: string) =>
    request<NativeResourceList>(
      `/api/gateway/deployments/${deploymentId}/native-resources`,
    ),
  get: (deploymentId: string, kind: string, resourceId: string) =>
    request<NativeResource>(
      `/api/gateway/deployments/${deploymentId}/native-resources/${kind}/${encodeURIComponent(resourceId)}`,
    ),
  create: (deploymentId: string, payload: CreateNativeResourcePayload) =>
    request<NativeResourceWriteResult>(
      `/api/gateway/deployments/${deploymentId}/native-resources`,
      { method: "POST", body: JSON.stringify(payload) },
    ),
  update: (deploymentId: string, kind: string, resourceId: string, payload: UpdateNativeResourcePayload) =>
    request<NativeResourceWriteResult>(
      `/api/gateway/deployments/${deploymentId}/native-resources/${kind}/${encodeURIComponent(resourceId)}`,
      { method: "PUT", body: JSON.stringify(payload) },
    ),
  remove: (deploymentId: string, kind: string, resourceId: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/native-resources/${kind}/${encodeURIComponent(resourceId)}`,
      { method: "DELETE" },
    ),
  importOne: (deploymentId: string, kind: NativeResourceKind, resourceId: string) =>
    request<NativeResourceWriteResult>(
      `/api/gateway/deployments/${deploymentId}/native-resources/import`,
      { method: "POST", body: JSON.stringify({ kind, resourceId }) },
    ),
  updateSettings: (deploymentId: string, enabled: boolean, version: string) =>
    request<NativeResourceSettings>(
      `/api/gateway/deployments/${deploymentId}/native-resources/settings`,
      { method: "PUT", body: JSON.stringify({ enabled, version }) },
    ),
};

export const resourcePatchesApi = {
  get: (deploymentId: string, kind: string, resourceId: string) =>
    request<ResourcePatchInfo>(
      `/api/gateway/deployments/${deploymentId}/resources/${kind}/${encodeURIComponent(resourceId)}/patch`,
    ),
  save: (deploymentId: string, kind: string, resourceId: string, patch: unknown, version: string | null) =>
    request<SaveResourcePatchResult>(
      `/api/gateway/deployments/${deploymentId}/resources/${kind}/${encodeURIComponent(resourceId)}/patch`,
      { method: "PUT", body: JSON.stringify({ patch, version }) },
    ),
  remove: (deploymentId: string, kind: string, resourceId: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/resources/${kind}/${encodeURIComponent(resourceId)}/patch`,
      { method: "DELETE" },
    ),
};
