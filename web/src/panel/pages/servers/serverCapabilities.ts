import type { Server, ServerAgentStatus } from "@/shared/api/types";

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
