import type {
  AppDeploymentSummary,
  GatewayRegistryEntry,
  Server,
} from "@/shared/api/types";
import { isOnline } from "../servers/serverFormat";
import { appTone, healthTone } from "./topologyFormat";

export function filterTopologySource(input: {
  gateways: GatewayRegistryEntry[];
  servers: Server[];
  apps: AppDeploymentSummary[];
  search: string;
  onlyIssues: boolean;
}) {
  const term = input.search.trim().toLowerCase();
  const hasFilter = term.length > 0 || input.onlyIssues;
  if (!hasFilter) {
    return {
      gateways: input.gateways,
      servers: input.servers,
      apps: input.apps,
      active: false,
    };
  }

  const gateways = input.gateways.filter((g) => {
    if (input.onlyIssues && healthTone(g.healthStatus) === "ok") return false;
    if (!term) return true;
    return g.name.toLowerCase().includes(term)
      || (g.hostNodeName ?? "").toLowerCase().includes(term)
      || g.adminUrl.toLowerCase().includes(term);
  });

  const servers = input.servers.filter((s) => {
    if (input.onlyIssues && isOnline(s)) return false;
    if (!term) return true;
    return s.name.toLowerCase().includes(term)
      || (s.hostname ?? "").toLowerCase().includes(term)
      || (s.privateIp ?? "").toLowerCase().includes(term)
      || (s.tunnelIp ?? "").toLowerCase().includes(term)
      || (s.publicIp ?? "").toLowerCase().includes(term);
  });

  const apps = input.apps.filter((a) => {
    if (input.onlyIssues && appTone(a.status, a.health) === "ok") return false;
    if (!term) return true;
    return a.name.toLowerCase().includes(term)
      || a.packageName.toLowerCase().includes(term)
      || a.nodeName.toLowerCase().includes(term);
  });

  return { gateways, servers, apps, active: true };
}
