export interface IdentityOverview {
  users: number;
  activeUsers: number;
  groups: number;
  clients: number;
  resources: number;
}

export interface GatewayDeploymentOverview {
  id: string;
  name: string;
  environmentName: string;
  healthStatus: string;
  appliedReleaseStatus: string | null;
  appliedVersion: number | null;
  driftOpen: boolean;
}

export interface GatewayOverview {
  environments: number;
  deployments: number;
  healthy: number;
  unreachable: number;
  pendingDrift: number;
  certificatesExpiring: number;
  certificatesExpired: number;
  items: GatewayDeploymentOverview[];
}

export interface ServerOverview {
  totalServers: number;
  onlineServers: number;
  offlineServers: number;
  pendingApprovals: number;
}

export interface OverviewResponse {
  product: string;
  version: string;
  serverTime: string;
  identity: IdentityOverview;
  gateway: GatewayOverview;
  servers: ServerOverview;
}
