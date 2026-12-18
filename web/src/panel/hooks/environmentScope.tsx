import { useQuery, useQueryClient } from "@tanstack/react-query";
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { setEnvironmentHeaderProvider, workspacesApi, type EnvironmentSummary } from "@/panel/api";
import { useSession } from "@/panel/hooks/panelSession";

const STORAGE_KEY = "cardo.panel.environmentId";

function readStoredEnvironmentId(): string | null {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY)?.trim();
    return raw ? raw : null;
  } catch {
    return null;
  }
}

function writeStoredEnvironmentId(id: string | null) {
  try {
    if (id) {
      window.localStorage.setItem(STORAGE_KEY, id);
    } else {
      window.localStorage.removeItem(STORAGE_KEY);
    }
  } catch {
    // 忽略隐私模式或禁用了存储的异常。
  }
}

let activeHeaderEnvironmentId: string | null = readStoredEnvironmentId();
setEnvironmentHeaderProvider(() => activeHeaderEnvironmentId);

export interface EnvironmentScopeValue {
  environments: readonly EnvironmentSummary[];
  current: EnvironmentSummary | null;
  environmentId: string | null;
  isPlatformAdmin: boolean;
  canManageAny: boolean;
  loading: boolean;
  setEnvironmentId: (id: string) => void;
}

const EnvironmentScopeContext = createContext<EnvironmentScopeValue | null>(null);

export function EnvironmentScopeProvider({ children }: { children: ReactNode }) {
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [selectedId, setSelectedId] = useState<string | null>(() => readStoredEnvironmentId());

  const accessible = useQuery({
    queryKey: ["environments", "accessible", user?.userId ?? null],
    queryFn: workspacesApi.accessible,
    enabled: Boolean(user),
    staleTime: 30_000,
  });

  const environments = accessible.data?.environments ?? [];
  const isPlatformAdmin = accessible.data?.isPlatformAdmin ?? false;

  const current = useMemo(() => {
    if (environments.length === 0) {
      return null;
    }

    return environments.find((env) => env.id === selectedId) ?? environments[0];
  }, [environments, selectedId]);

  const effectiveId = current?.id ?? selectedId;
  activeHeaderEnvironmentId = effectiveId;

  useEffect(() => {
    setEnvironmentHeaderProvider(() => activeHeaderEnvironmentId);
    return () => setEnvironmentHeaderProvider(null);
  }, []);

  useEffect(() => {
    if (!current || current.id === selectedId) {
      return;
    }

    activeHeaderEnvironmentId = current.id;
    writeStoredEnvironmentId(current.id);
    setSelectedId(current.id);
  }, [current, selectedId]);

  const setEnvironmentId = useCallback(
    (id: string) => {
      if (!id || id === activeHeaderEnvironmentId) {
        return;
      }

      activeHeaderEnvironmentId = id;
      writeStoredEnvironmentId(id);
      setSelectedId(id);
      void queryClient.invalidateQueries({
        predicate: (query) => query.queryKey[0] !== "environments" || query.queryKey[1] !== "accessible",
      });
    },
    [queryClient],
  );

  const canManageAny = isPlatformAdmin || environments.some((env) => env.effectiveRole === "admin");

  const value = useMemo<EnvironmentScopeValue>(
    () => ({
      environments,
      current,
      environmentId: effectiveId,
      isPlatformAdmin,
      canManageAny,
      loading: accessible.isLoading,
      setEnvironmentId,
    }),
    [accessible.isLoading, canManageAny, current, effectiveId, environments, isPlatformAdmin, setEnvironmentId],
  );

  return (
    <EnvironmentScopeContext.Provider value={value}>
      {children}
    </EnvironmentScopeContext.Provider>
  );
}

export function useEnvironmentScope(): EnvironmentScopeValue {
  const ctx = useContext(EnvironmentScopeContext);
  if (!ctx) {
    throw new Error("useEnvironmentScope must be used inside EnvironmentScopeProvider");
  }
  return ctx;
}
