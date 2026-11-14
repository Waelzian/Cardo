import { useQuery } from '@tanstack/react-query';
import { api } from '../api';
import type { UserListQuery } from '../api';

export function useUsers(query: UserListQuery) {
  return useQuery({
    queryKey: ['users', query],
    queryFn: () => api.users.list(query),
    placeholderData: (previous) => previous,
  });
}

export function useUser(id: string | undefined) {
  return useQuery({
    queryKey: ['user', id],
    queryFn: () => api.users.get(id!),
    enabled: Boolean(id),
  });
}

export function useGroups() {
  return useQuery({
    queryKey: ['groups'],
    queryFn: api.groups.list,
  });
}

export function useSecuritySettings() {
  return useQuery({
    queryKey: ['platform-security'],
    queryFn: api.platformSecurity,
  });
}
