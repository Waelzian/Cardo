import { useQuery } from '@tanstack/react-query';
import { api } from '../api';
import type { ClientListQuery } from '../api';

export function useClients(query: ClientListQuery) {
  return useQuery({
    queryKey: ['clients', query],
    queryFn: () => api.clients.list(query),
    placeholderData: (previous) => previous,
  });
}

export function useClient(id: string | undefined) {
  return useQuery({
    queryKey: ['client', id],
    queryFn: () => api.clients.get(id!),
    enabled: Boolean(id),
  });
}

export function useResources() {
  return useQuery({
    queryKey: ['resources'],
    queryFn: api.resources.list,
  });
}

export function useResource(id: string | undefined) {
  return useQuery({
    queryKey: ['resource', id],
    queryFn: () => api.resources.get(id!),
    enabled: Boolean(id),
  });
}

export function usePlatformScopes() {
  return useQuery({
    queryKey: ['platform-scopes'],
    queryFn: api.resources.platformScopes,
  });
}

export function useAllScopes() {
  return useQuery({
    queryKey: ['all-scopes'],
    queryFn: api.resources.allScopes,
  });
}

export function useRoles() {
  return useQuery({
    queryKey: ['roles'],
    queryFn: api.roles.list,
  });
}

export function usePermissionCatalog() {
  return useQuery({
    queryKey: ['role-permissions'],
    queryFn: api.roles.permissions,
  });
}

export function useSigningKeys() {
  return useQuery({
    queryKey: ['signing-keys'],
    queryFn: api.signingKeys.list,
  });
}

export function useOidcSettings() {
  return useQuery({
    queryKey: ['oidc-settings'],
    queryFn: api.oidcSettings.get,
  });
}
