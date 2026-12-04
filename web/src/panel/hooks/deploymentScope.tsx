import { useQuery } from "@tanstack/react-query";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  type ReactNode,
} from "react";
import { useSearchParams } from "react-router-dom";
import { deploymentsApi, environmentsApi } from "@/panel/api";
import type { DeploymentSummary, GatewayEnvironment } from "@/shared/api/types";

type DeploymentScopeValue = {
  environments: GatewayEnvironment[];
  deployments: DeploymentSummary[];
  envId: string | null;
  depId: string | null;
  loading: boolean;
  error: unknown;
  setEnv: (id: string) => void;
  setDep: (id: string) => void;
};

const DeploymentScopeContext = createContext<DeploymentScopeValue | null>(null);

/**
 * Environment + deployment scope for every gateway page. The URL is the source
 * of truth (`?env=&dep=`), so a gateway view is always shareable and the top-bar
 * selector never invents a second, hidden scope.
 */
export function DeploymentScopeProvider({
  enabled,
  children,
}: {
  enabled: boolean;
  children: ReactNode;
}) {
  const [params, setParams] = useSearchParams();

  const environments = useQuery({
    queryKey: ["gateway-environments", "scope"],
    queryFn: () => environmentsApi.list({ pageSize: 100 }),
    enabled,
    staleTime: 30_000,
  });

  const environmentList = environments.data?.items ?? [];
  const envParam = params.get("env");
  const envId = environmentList.some((item) => item.id === envParam)
    ? envParam
    : (environmentList[0]?.id ?? null);

  const deployments = useQuery({
    queryKey: ["gateway-deployments", "scope", envId],
    queryFn: () => deploymentsApi.list(envId!, { pageSize: 100 }),
    enabled: enabled && Boolean(envId),
    staleTime: 15_000,
  });

  const deploymentList = deployments.data?.items ?? [];
  const depParam = params.get("dep");
  const depId = deploymentList.some((item) => item.id === depParam)
    ? depParam
    : (deploymentList[0]?.id ?? null);

  useEffect(() => {
    if (!enabled || !envId) {
      return;
    }

    const next = new URLSearchParams(params);
    let changed = false;

    if (next.get("env") !== envId) {
      next.set("env", envId);
      changed = true;
    }

    if (depId && next.get("dep") !== depId) {
      next.set("dep", depId);
      changed = true;
    }

    if (changed) {
      setParams(next, { replace: true });
    }
  }, [depId, enabled, envId, params, setParams]);

  const setEnv = useCallback(
    (id: string) => {
      const next = new URLSearchParams(params);
      next.set("env", id);
      next.delete("dep");
      setParams(next, { replace: true });
    },
    [params, setParams],
  );

  const setDep = useCallback(
    (id: string) => {
      const next = new URLSearchParams(params);
      next.set("dep", id);
      setParams(next, { replace: true });
    },
    [params, setParams],
  );

  const value = useMemo<DeploymentScopeValue>(
    () => ({
      environments: environmentList,
      deployments: deploymentList,
      envId,
      depId,
      loading: environments.isLoading || deployments.isLoading,
      error: environments.error ?? deployments.error,
      setEnv,
      setDep,
    }),
    [
      deploymentList,
      deployments.error,
      deployments.isLoading,
      depId,
      envId,
      environmentList,
      environments.error,
      environments.isLoading,
      setEnv,
      setDep,
    ],
  );

  return (
    <DeploymentScopeContext.Provider value={value}>{children}</DeploymentScopeContext.Provider>
  );
}

export function useDeploymentScope(): DeploymentScopeValue {
  const value = useContext(DeploymentScopeContext);
  if (!value) {
    throw new Error("useDeploymentScope must be used inside DeploymentScopeProvider");
  }

  return value;
}
