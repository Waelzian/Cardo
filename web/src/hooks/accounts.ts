import { useQuery } from '@tanstack/react-query';
import { api } from '../api';

export function useAccounts() {
  return useQuery({
    queryKey: ['accounts'],
    queryFn: api.accounts,
    staleTime: 30_000,
  });
}
