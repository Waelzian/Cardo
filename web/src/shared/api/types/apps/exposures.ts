export interface ExposeToGatewayPayload {
  gatewayDeploymentId: string;
  applicationName: string;
  networkMode: "same-host" | "lan" | "tunnel" | "public" | "custom";
  targetPort: number;
  protocol: "http" | "tcp" | "udp";
  serverId?: string | null;
  upstreamHost?: string | null;
  domain?: string | null;
  pathPrefix: string;
  authMode: "public" | "login" | "role" | "api_key";
  resourceIdentifier?: string | null;
  consumerGroupId?: string | null;
  roleScopes?: string | null;
  listenPort?: number | null;
  sourceType: "node" | "container" | "deployment";
  sourceId: string;
}

export interface GatewayExposureResult {
  gatewayDeploymentId: string;
  applicationId: string;
  clusterId: string;
  routeId: string;
  routeName: string;
  upstreamHost: string;
  targetPort: number;
  accessUrl: string;
  published: boolean;
  releaseId: string | null;
  publishWarning: string | null;
}

export interface GatewayExposureItem {
  gatewayDeploymentId: string;
  routeId: string;
  routeName: string;
  applicationId: string;
  applicationName: string;
  kind: string;
  hosts: string[];
  paths: string[];
  upstreamHost: string;
  upstreamPort: number;
  listenPort: number | null;
  protection: string;
  sourceType: string | null;
  sourceId: string | null;
  enabled: boolean;
  createdAt: string;
}

export interface GatewayExposureList {
  items: GatewayExposureItem[];
}
