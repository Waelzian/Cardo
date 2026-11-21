export interface IdentityOverview {
  users: number;
  activeUsers: number;
  groups: number;
  clients: number;
  resources: number;
}

export interface OverviewResponse {
  product: string;
  version: string;
  serverTime: string;
  identity: IdentityOverview;
}
