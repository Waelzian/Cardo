import { useQuery } from '@tanstack/react-query';
import { api } from '../api';

export function useAccountSecurity() {
  return useQuery({
    queryKey: ['account-security'],
    queryFn: api.account.security,
  });
}

export function useAccountProfile() {
  return useQuery({
    queryKey: ['account-profile'],
    queryFn: api.account.profile,
  });
}

export function useAccountAuthorizations() {
  return useQuery({
    queryKey: ['account-authorizations'],
    queryFn: api.account.authorizations,
  });
}

export function useUserSessions(id: string | undefined) {
  return useQuery({
    queryKey: ['user-sessions', id],
    queryFn: () => api.users.sessions(id!),
    enabled: Boolean(id),
  });
}

export function usePublicSecurityPolicy() {
  return useQuery({
    queryKey: ['public-security-policy'],
    queryFn: api.publicSecurityPolicy,
    staleTime: 60_000,
  });
}

export function useRegistrationStatus() {
  return useQuery({
    queryKey: ['registration-status'],
    queryFn: api.registrationStatus,
    staleTime: 60_000,
  });
}
