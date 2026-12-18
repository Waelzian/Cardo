import type { Server, ServerAgentStatus, ServerCapabilityEntry } from "@/shared/api/types";
import type { MessageKey } from "@/shared/i18n/messages";
import { reasonLabel, remediationLabel } from "../gateway/shared/capabilityReason";

type Translate = (key: MessageKey, params?: Record<string, string | number>) => string;

export const SERVER_CAPABILITIES = [
  "terminal",
  "files",
  "processes",
  "systemd",
  "cron",
  "log-follow",
  "container-ops",
  "app-deploy",
  "process-deploy",
  "bulk",
] as const;

export type ServerCapability = (typeof SERVER_CAPABILITIES)[number];

export function supportsCapability(
  server: Pick<Server, "agent">,
  capability: ServerCapability | string,
): boolean {
  return server.agent?.capabilities?.includes(capability) === true;
}

export function serverAgentCapabilities(agent: ServerAgentStatus | null | undefined): string[] {
  return agent?.capabilities ?? [];
}

/** 从代理能力清单中读取单个能力的结构化原因。 */
export function manifestEntry(
  server: Pick<Server, "agent">,
  capability: ServerCapability | string,
): ServerCapabilityEntry | null {
  const entries = server.agent?.capabilityManifest?.capabilities ?? [];
  return entries.find((entry) => entry.name === capability) ?? null;
}

export function capabilityReasonText(
  t: Translate,
  server: Pick<Server, "agent">,
  capability: ServerCapability | string,
): string {
  const entry = manifestEntry(server, capability);
  const code = entry?.reasonCode || "capability_unavailable";
  const label = reasonLabel(t, code, code);
  const detail = entry?.reasonDetail?.trim();
  return detail ? `${label} · ${detail}` : label;
}

/** 能力不可用时的界面文案：优先使用清单中的原因码、探测细节与修复建议。 */
export function capabilityUnavailable(
  t: Translate,
  server: Pick<Server, "agent">,
  capability: ServerCapability | string,
  fallbackCode = "capability_unavailable",
): { title: string; description: string } {
  const entry = manifestEntry(server, capability);
  const code = entry?.reasonCode || fallbackCode;
  const title = reasonLabel(t, code, code);
  const detail = entry?.reasonDetail?.trim();
  const remediation = remediationLabel(t, code)
    || t("gateway.capability.remediation.capability_unavailable");
  return { title, description: detail || remediation };
}

export function tabUnavailableReasonKey(tab: string): string | null {
  switch (tab) {
    case "processes":
      return "gateway.capability.reason.capability_unavailable";
    case "files":
      return "gateway.capability.reason.files_disabled";
    case "terminal":
      return "gateway.capability.reason.terminal_disabled";
    default:
      return null;
  }
}

export interface DiscoveredInterface {
  name: string;
  ip: string;
  scope: "lan" | "tunnel" | "public";
  family: "ipv4" | "ipv6";
}

export interface DiscoveredNetworkFacts {
  interfaces: DiscoveredInterface[];
  suggestedPrivateIp?: string;
  suggestedTunnelIp?: string;
  suggestedPublicIp?: string;
}

export function extractNetworkFacts(server: Pick<Server, "agent"> | null | undefined): DiscoveredNetworkFacts | null {
  if (!server) return null;
  const entry = manifestEntry(server, "network-interfaces");
  if (!entry?.factsJson) return null;
  try {
    const parsed = JSON.parse(entry.factsJson) as DiscoveredNetworkFacts;
    if (!Array.isArray(parsed.interfaces)) return null;
    return parsed;
  } catch {
    return null;
  }
}
