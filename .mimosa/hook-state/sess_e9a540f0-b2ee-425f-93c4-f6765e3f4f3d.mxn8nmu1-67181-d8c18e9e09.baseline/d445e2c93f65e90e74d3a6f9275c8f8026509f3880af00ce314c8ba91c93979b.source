import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  createContext,
  useCallback,
  useContext,
  useMemo,
  type ReactNode,
} from "react";
import { authApi, ApiError } from "@/portal/api";
import type { SessionUser } from "@/shared/api/types";

type SessionValue = {
  user: SessionUser | null;
  loading: boolean;
  refresh: () => Promise<SessionUser | null>;
  setUser: (user: SessionUser | null) => void;
  logout: () => Promise<SessionUser | null>;
};

const SessionContext = createContext<SessionValue | null>(null);

async function loadSession(): Promise<SessionUser | null> {
  try {
    return await authApi.me();
  } catch (error) {
    if (error instanceof ApiError && (error.status === 401 || error.code === "not_initialized")) {
      return null;
    }

    throw error;
  }
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const query = useQuery<SessionUser | null>({
    queryKey: ["session"],
    queryFn: loadSession,
    retry: false,
    staleTime: 30_000,
    refetchOnWindowFocus: true,
  });

  const setUser = useCallback(
    (user: SessionUser | null) => {
      queryClient.setQueryData(["session"], user);
    },
    [queryClient],
  );

  const refresh = useCallback(async () => {
    const result = await query.refetch();
    return result.data ?? null;
  }, [query]);

  const logout = useCallback(async () => {
    let activeUser: SessionUser | null = null;
    try {
      const result = await authApi.logout();
      activeUser = result.activeUser;
    } catch {
      // 网络故障或会话已失效时，本地状态仍要清空；调用方不应因退出失败卡在页面上。
    } finally {
      queryClient.clear();
      setUser(activeUser);
    }

    return activeUser;
  }, [queryClient, setUser]);

  const value = useMemo<SessionValue>(
    () => ({
      user: query.data ?? null,
      loading: query.isLoading,
      refresh,
      setUser,
      logout,
    }),
    [logout, query.data, query.isLoading, refresh, setUser],
  );

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}

export function useSession(): SessionValue {
  const value = useContext(SessionContext);
  if (!value) {
    throw new Error("useSession must be used inside SessionProvider");
  }

  return value;
}
