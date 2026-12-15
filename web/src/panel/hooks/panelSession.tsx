import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  type ReactNode,
} from "react";
import { panelAuthApi } from "@/panel/api/panelAuth";
import { ApiError, setForbiddenHandler } from "@/shared/api/http";
import type { PanelSession } from "@/shared/api/types";

type PanelSessionValue = {
  user: PanelSession | null;
  loading: boolean;
  /** IdP 不可用：保留 Cookie 与已知会话，不把用户踢回登录页。 */
  unavailable: boolean;
  refresh: () => Promise<PanelSession | null>;
  setUser: (user: PanelSession | null) => void;
  /** 结束面板会话并跳转 IdP end-session；break-glass 直接回登录页。 */
  logout: () => Promise<void>;
};

const PanelSessionContext = createContext<PanelSessionValue | null>(null);

function withDerivedFlags(session: PanelSession): PanelSession {
  return {
    ...session,
    id: session.userId,
    isPlatformAdmin:
      session.roles.includes("platform-admin")
      || session.permissions.includes("platform.admin"),
  };
}

async function loadSession(): Promise<PanelSession | null> {
  try {
    return withDerivedFlags(await panelAuthApi.session());
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      return null;
    }

    throw error;
  }
}

export function PanelSessionProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const query = useQuery<PanelSession | null>({
    queryKey: ["panel-session"],
    queryFn: loadSession,
    retry: false,
    staleTime: 5_000,
    refetchOnWindowFocus: true,
  });

  const setUser = useCallback(
    (user: PanelSession | null) => {
      queryClient.setQueryData(["panel-session"], user);
    },
    [queryClient],
  );

  const refresh = useCallback(async () => {
    const result = await query.refetch();
    return result.data ?? null;
  }, [query]);

  // 403 可能来自权限被实时撤销：立即刷新会话，更新前端权限展示。
  useEffect(() => {
    setForbiddenHandler(() => {
      void queryClient.invalidateQueries({ queryKey: ["panel-session"] });
    });
    return () => setForbiddenHandler(null);
  }, [queryClient]);

  const logout = useCallback(async () => {
    const current = queryClient.getQueryData<PanelSession | null>(["panel-session"]);

    try {
      const result = await panelAuthApi.logout();
      window.location.assign(current?.breakGlass ? "/login" : result.endSessionUrl);
    } finally {
      queryClient.clear();
      setUser(null);
    }
  }, [queryClient, setUser]);

  const unavailable = query.isError
    && query.error instanceof ApiError
    && (query.error.status === 502 || query.error.status === 503 || query.error.status === 504);

  const value = useMemo<PanelSessionValue>(
    () => ({
      user: query.data ?? null,
      loading: query.isLoading,
      unavailable,
      refresh,
      setUser,
      logout,
    }),
    [logout, query.data, query.isLoading, refresh, setUser, unavailable],
  );

  return (
    <PanelSessionContext.Provider value={value}>{children}</PanelSessionContext.Provider>
  );
}

export function useSession(): PanelSessionValue {
  const value = useContext(PanelSessionContext);
  if (!value) {
    throw new Error("useSession must be used inside PanelSessionProvider");
  }

  return value;
}
