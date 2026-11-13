import { useQuery } from '@tanstack/react-query';
import { api, ApiError } from './api/client';
import type { SessionUser } from './api/types';

export function useSession() {
  return useQuery<SessionUser | null>({
    queryKey: ['session'],
    queryFn: async () => {
      try {
        return await api.me();
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) {
          return null;
        }

        throw error;
      }
    },
    staleTime: 30_000,
  });
}

export function useSetupStatus() {
  return useQuery({
    queryKey: ['setup-status'],
    queryFn: api.setupStatus,
    retry: false,
    staleTime: 10_000,
  });
}

export function usePlatformInfo() {
  return useQuery({
    queryKey: ['platform-info'],
    queryFn: api.platformInfo,
    staleTime: 15_000,
  });
}
