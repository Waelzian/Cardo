export type GatewayProtection = 'bearer' | 'session' | 'public';

export type GatewayApplyStatus = 'applied' | 'pending' | 'failed';

export interface GatewayApply {
  version: number;
  status: GatewayApplyStatus;
  appliedAt: string | null;
  error: string | null;
}

export interface GatewaySaveResponse<T> {
  value: T;
  apply: GatewayApply;
}

export interface GatewayDeleteValue {
  cascadedRoutes: number;
}

export interface GatewayConfigStatus {
  desiredVersion: number;
  appliedVersion: number;
  status: GatewayApplyStatus;
  appliedAt: string | null;
  lastError: string | null;
}

export interface GatewayApplicationSummary {
  id: string;
  name: string;
  displayName: string;
  enabled: boolean;
  routeCount: number;
  bearerRouteCount: number;
  sessionRouteCount: number;
  publicRouteCount: number;
  updatedAt: string;
}

export interface GatewayRoute {
  id: string;
  applicationId: string;
  applicationName: string;
  clusterId: string;
  clusterName: string;
  clusterDisplayName: string;
  name: string;
  displayName: string;
  protection: GatewayProtection;
  resourceIdentifier: string | null;
  requiredScopes: string[];
  stripAuthorization: boolean;
  hosts: string[];
  pathPrefix: string | null;
  pathPattern: string | null;
  stripPrefix: boolean;
  methods: string[];
  order: number;
  enabled: boolean;
  updatedAt: string;
  metadata: Record<string, string>;
}

export interface GatewayApplicationDetail {
  summary: GatewayApplicationSummary;
  description: string | null;
  routes: GatewayRoute[];
}

export interface GatewayApplicationRequest {
  name: string;
  displayName: string;
  description: string | null;
  enabled: boolean;
}

export interface GatewayRouteRequest {
  name: string;
  displayName: string;
  clusterId: string;
  protection: GatewayProtection;
  resourceIdentifier: string | null;
  requiredScopes: string[];
  stripAuthorization: boolean;
  hosts: string[];
  pathPrefix: string | null;
  pathPattern: string | null;
  stripPrefix: boolean;
  methods: string[];
  order: number;
  metadata: Record<string, string>;
  enabled: boolean;
}

export interface GatewayClusterSummary {
  id: string;
  name: string;
  displayName: string;
  enabled: boolean;
  destinationCount: number;
  enabledDestinationCount: number;
  referencedRouteCount: number;
  updatedAt: string;
}

export interface GatewayDestination {
  id: string;
  clusterId: string;
  name: string;
  address: string;
  host: string | null;
  enabled: boolean;
  updatedAt: string;
  metadata: Record<string, string>;
}

export interface GatewayClusterReference {
  applicationId: string;
  applicationName: string;
  applicationDisplayName: string;
  routeId: string;
  routeName: string;
  routeDisplayName: string;
  protection: GatewayProtection;
  resourceIdentifier: string | null;
}

export interface GatewayClusterDetail {
  summary: GatewayClusterSummary;
  description: string | null;
  metadata: Record<string, string>;
  destinations: GatewayDestination[];
  references: GatewayClusterReference[];
}

export interface GatewayClusterRequest {
  name: string;
  displayName: string;
  description: string | null;
  enabled: boolean;
  metadata: Record<string, string>;
}

export interface GatewayDestinationRequest {
  name: string;
  address: string;
  host: string | null;
  enabled: boolean;
  metadata: Record<string, string>;
}
