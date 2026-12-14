import type { AppDeploymentPortSummary, Server } from "@/shared/api/types";

/** 应用暴露到网关时的网络选路。 */
export type ExposeMode = "same-host" | "lan" | "tunnel" | "public" | "custom";
export type ExposeProtection = "anonymous" | "bearer" | "api_key";

export const EXPOSE_MODES: ExposeMode[] = ["same-host", "lan", "tunnel", "public"];

export const CONTAINER_HOST_ALIAS = "host.docker.internal";

type NetworkSurfaces = Pick<Server, "privateIp" | "tunnelIp" | "publicIp">;

/** 各网络模式对应的上游主机名；缺对应地址时返回 null。 */
export function resolveExposeHost(mode: ExposeMode, server: NetworkSurfaces | null): string | null {
  switch (mode) {
    case "same-host":
      return CONTAINER_HOST_ALIAS;
    case "lan":
      return server?.privateIp ?? null;
    case "tunnel":
      return server?.tunnelIp ?? null;
    case "public":
      return server?.publicIp ?? null;
    case "custom":
      return null;
  }
}

/** 同一物理机优先；否则按内网 → 隧道 → 公网的能力顺序回退。 */
export function defaultExposeMode(
  gatewayHostNodeId: string | null,
  appNodeId: string,
  server: NetworkSurfaces | null,
): ExposeMode {
  if (gatewayHostNodeId && gatewayHostNodeId === appNodeId) {
    return "same-host";
  }

  if (server?.privateIp) return "lan";
  if (server?.tunnelIp) return "tunnel";
  if (server?.publicIp) return "public";
  return "same-host";
}

export function modeUnavailable(mode: ExposeMode, server: NetworkSurfaces | null): boolean {
  return mode !== "same-host" && resolveExposeHost(mode, server) === null;
}

/** 生成上游集群名与路由名，去掉空白并截断到后端限制内。 */
export function exposeResourceName(prefix: string, deploymentName: string, port: AppDeploymentPortSummary): string {
  const slug = `${deploymentName}-${port.portName || port.containerName}-${port.hostPort}`
    .replace(/\s+/g, "-")
    .slice(0, 80);
  return `${prefix}-${slug}`;
}
