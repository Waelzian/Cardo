import { queryString, request } from "@/shared/api/http";
import type {
  CreateServerNetworkPayload,
  CreateServerVolumePayload,
  DeployServerStackPayload,
  PullServerImagePayload,
  ServerContainerDetail,
  ServerContainerOperationResult,
  ServerContainerStats,
  ServerContainerSummary,
  ServerImageSummary,
  ServerNetworkSummary,
  ServerStackSummary,
  ServerVolumeSummary,
  ValidateServerStackResult,
} from "@/shared/api/types";

function serverPath(id: string, suffix: string): string {
  return `/api/servers/${id}${suffix}`;
}

/** 容器工作台：容器/镜像/卷/网络/Compose Stack。 */
export const serversContainersApi = {
  containers: {
    list: (id: string) => request<ServerContainerSummary[]>(serverPath(id, "/containers")),
    inspect: (id: string, containerId: string) =>
      request<ServerContainerDetail>(serverPath(id, `/containers/${encodeURIComponent(containerId)}`)),
    stats: (id: string, containerId: string) =>
      request<ServerContainerStats>(serverPath(id, `/containers/${encodeURIComponent(containerId)}/stats`)),
    action: (id: string, containerId: string, action: string, payload?: unknown) =>
      request<ServerContainerOperationResult>(
        serverPath(id, `/containers/${encodeURIComponent(containerId)}/actions/${action}`),
        { method: "POST", body: JSON.stringify(payload ?? {}) },
      ),
  },

  images: {
    list: (id: string) => request<ServerImageSummary[]>(serverPath(id, "/images")),
    pull: (id: string, payload: PullServerImagePayload) =>
      request<ServerContainerOperationResult>(serverPath(id, "/images/pull"), {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    tag: (id: string, source: string, target: string) =>
      request<ServerContainerOperationResult>(serverPath(id, "/images/tag"), {
        method: "POST",
        body: JSON.stringify({ source, target }),
      }),
    remove: (id: string, reference: string) =>
      request<ServerContainerOperationResult>(
        serverPath(id, `/images${queryString({ reference })}`),
        { method: "DELETE" },
      ),
    prune: (id: string) =>
      request<ServerContainerOperationResult>(serverPath(id, "/images/prune"), { method: "POST" }),
  },

  volumes: {
    list: (id: string) => request<ServerVolumeSummary[]>(serverPath(id, "/volumes")),
    create: (id: string, payload: CreateServerVolumePayload) =>
      request<ServerContainerOperationResult>(serverPath(id, "/volumes"), {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    remove: (id: string, name: string) =>
      request<ServerContainerOperationResult>(
        serverPath(id, `/volumes/${encodeURIComponent(name)}`),
        { method: "DELETE" },
      ),
    prune: (id: string) =>
      request<ServerContainerOperationResult>(serverPath(id, "/volumes/prune"), { method: "POST" }),
  },

  networks: {
    list: (id: string) => request<ServerNetworkSummary[]>(serverPath(id, "/networks")),
    create: (id: string, payload: CreateServerNetworkPayload) =>
      request<ServerContainerOperationResult>(serverPath(id, "/networks"), {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    attach: (id: string, name: string, containerId: string) =>
      request<ServerContainerOperationResult>(
        serverPath(id, `/networks/${encodeURIComponent(name)}/members`),
        { method: "POST", body: JSON.stringify({ containerId }) },
      ),
    remove: (id: string, name: string) =>
      request<ServerContainerOperationResult>(
        serverPath(id, `/networks/${encodeURIComponent(name)}`),
        { method: "DELETE" },
      ),
    prune: (id: string) =>
      request<ServerContainerOperationResult>(serverPath(id, "/networks/prune"), { method: "POST" }),
  },

  stacks: {
    list: (id: string) => request<ServerStackSummary[]>(serverPath(id, "/stacks")),
    validate: (id: string, yaml: string) =>
      request<ValidateServerStackResult>(serverPath(id, "/stacks/validate"), {
        method: "POST",
        body: JSON.stringify({ yaml }),
      }),
    deploy: (id: string, name: string, payload: DeployServerStackPayload) =>
      request<ServerStackSummary>(serverPath(id, `/stacks/${encodeURIComponent(name)}`), {
        method: "PUT",
        body: JSON.stringify(payload),
      }),
    action: (id: string, name: string, action: "start" | "stop" | "remove", purgeVolumes = false) =>
      request<ServerContainerOperationResult>(
        serverPath(id, `/stacks/${encodeURIComponent(name)}/actions/${action}`),
        { method: "POST", body: JSON.stringify({ purgeVolumes }) },
      ),
  },
};
