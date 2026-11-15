import type { ClientDetail, UpdateClientRequest } from '../../../api/types';

export function buildUpdatePayload(
  client: ClientDetail,
  overrides: Partial<UpdateClientRequest> = {},
): UpdateClientRequest {
  return {
    displayName: client.summary.displayName,
    description: client.description,
    enabled: client.summary.enabled,
    consentMode: client.summary.consentMode,
    allowOfflineAccess: client.summary.allowOfflineAccess,
    redirectUris: client.redirectUris,
    postLogoutRedirectUris: client.postLogoutRedirectUris,
    allowedResourceIds: client.allowedResources.map((item) => item.id),
    allowedScopeIds: client.allowedScopes
      .filter((scope) => scope.name !== 'offline_access')
      .map((scope) => scope.id),
    accessTokenLifetimeSeconds: client.accessTokenLifetimeSeconds,
    idTokenLifetimeSeconds: client.idTokenLifetimeSeconds,
    refreshTokenLifetimeDays: client.refreshTokenLifetimeDays,
    ...overrides,
  };
}
