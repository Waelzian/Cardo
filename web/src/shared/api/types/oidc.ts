export type OidcClientType = "web" | "spa" | "native" | "device" | "service";
export type ConsentMode = "user" | "preauthorized";

export interface ClientResourceRef {
  id: string;
  identifier: string;
  displayName: string;
  enabled: boolean;
}

export interface ClientScopeRef {
  id: string;
  name: string;
  displayName: string;
  description: string | null;
  resourceId: string | null;
  resourceIdentifier: string | null;
  resourceDisplayName: string | null;
  isBuiltin: boolean;
}

export interface ClientSecretInfo {
  id: string;
  hint: string;
  createdAt: string;
  expiresAt: string | null;
  revokedAt: string | null;
}

export interface ClientSummary {
  id: string;
  clientId: string;
  displayName: string;
  type: OidcClientType;
  enabled: boolean;
  isSystem: boolean;
  consentMode: ConsentMode;
  allowOfflineAccess: boolean;
  grantTypes: string[];
  createdAt: string;
  updatedAt: string;
}

export interface ClientListResponse {
  items: ClientSummary[];
  total: number;
  page: number;
  pageSize: number;
}

export interface ClientDetail {
  summary: ClientSummary;
  description: string | null;
  redirectUris: string[];
  postLogoutRedirectUris: string[];
  secrets: ClientSecretInfo[];
  allowedResources: ClientResourceRef[];
  allowedScopes: ClientScopeRef[];
  accessTokenLifetimeSeconds: number | null;
  idTokenLifetimeSeconds: number | null;
  refreshTokenLifetimeDays: number | null;
  warnings: string[];
}

export interface ClientWritePayload {
  displayName: string;
  description: string | null;
  enabled: boolean;
  consentMode: ConsentMode;
  allowOfflineAccess: boolean;
  redirectUris: string[];
  postLogoutRedirectUris: string[];
  allowedResourceIds: string[];
  allowedScopeIds: string[];
  accessTokenLifetimeSeconds: number | null;
  idTokenLifetimeSeconds: number | null;
  refreshTokenLifetimeDays: number | null;
}

export interface CreateClientPayload extends ClientWritePayload {
  clientId: string;
  type: OidcClientType;
}

export interface CreateClientResponse {
  client: ClientDetail;
  clientSecret: string | null;
}

export interface CreateClientSecretResponse {
  id: string;
  hint: string;
  clientSecret: string;
  createdAt: string;
}

export interface ScopeInfo {
  id: string;
  name: string;
  displayName: string;
  description: string | null;
  isBuiltin: boolean;
  resourceId: string | null;
  clientCount: number;
  createdAt: string;
}

export interface ResourceSummary {
  id: string;
  identifier: string;
  displayName: string;
  enabled: boolean;
  scopeCount: number;
  clientCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface ResourceDetail {
  summary: ResourceSummary;
  description: string | null;
  accessTokenLifetimeSeconds: number | null;
  includeEmailClaim: boolean;
  includeGroupsClaim: boolean;
  scopes: ScopeInfo[];
}

export interface ResourceWritePayload {
  displayName: string;
  description: string | null;
  enabled: boolean;
  accessTokenLifetimeSeconds: number | null;
  includeEmailClaim: boolean;
  includeGroupsClaim: boolean;
}

export interface CreateResourcePayload extends ResourceWritePayload {
  identifier: string;
}

export interface SigningKeyInfo {
  kid: string;
  algorithm: string;
  status: string;
  createdAt: string;
  activatedAt: string;
  retireAt: string | null;
  retiredAt: string | null;
}
