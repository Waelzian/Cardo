export type OidcClientType = 'web' | 'spa' | 'native' | 'device' | 'service';

export type ConsentMode = 'user' | 'preauthorized';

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
  consentMode: ConsentMode;
  allowOfflineAccess: boolean;
  grantTypes: string[];
  createdAt: string;
  updatedAt: string;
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

export interface ClientListResponse {
  items: ClientSummary[];
  total: number;
  page: number;
  pageSize: number;
}

export interface CreateClientRequest {
  clientId: string;
  displayName: string;
  description: string | null;
  type: OidcClientType;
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

export interface UpdateClientRequest {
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

export interface CreateResourceRequest {
  identifier: string;
  displayName: string;
  description: string | null;
  enabled: boolean;
  accessTokenLifetimeSeconds: number | null;
  includeEmailClaim: boolean;
  includeGroupsClaim: boolean;
}

export interface UpdateResourceRequest {
  displayName: string;
  description: string | null;
  enabled: boolean;
  accessTokenLifetimeSeconds: number | null;
  includeEmailClaim: boolean;
  includeGroupsClaim: boolean;
}

export interface CreateScopeRequest {
  name: string;
  displayName: string;
  description: string | null;
}

export interface UpdateScopeRequest {
  displayName: string;
  description: string | null;
}

export interface RoleRef {
  id: string;
  name: string;
  isBuiltin: boolean;
}

export interface RoleInfo {
  id: string;
  name: string;
  description: string | null;
  isBuiltin: boolean;
  permissions: string[];
  userCount: number;
  groupCount: number;
  createdAt: string;
}

export interface PermissionInfo {
  value: string;
  group: string;
  displayName: string;
  description: string | null;
}

export interface CreateRoleRequest {
  name: string;
  description: string | null;
  permissions: string[];
}

export interface UpdateRoleRequest {
  name: string;
  description: string | null;
  permissions: string[];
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

export interface OidcSettingsInfo {
  accessTokenLifetimeSeconds: number;
  idTokenLifetimeSeconds: number;
  refreshTokenLifetimeDays: number;
  authorizationCodeLifetimeSeconds: number;
  deviceCodeLifetimeSeconds: number;
  devicePollIntervalSeconds: number;
  internalTokenLifetimeSeconds: number;
  internalTokenGroupsLimit: number;
  maxAccessTokenLifetimeSeconds: number;
  maxIdTokenLifetimeSeconds: number;
  maxRefreshTokenLifetimeDays: number;
}

export interface UpdateOidcSettingsRequest {
  accessTokenLifetimeSeconds: number;
  idTokenLifetimeSeconds: number;
  refreshTokenLifetimeDays: number;
  authorizationCodeLifetimeSeconds: number;
  deviceCodeLifetimeSeconds: number;
  devicePollIntervalSeconds: number;
  internalTokenLifetimeSeconds: number;
  internalTokenGroupsLimit: number;
}
