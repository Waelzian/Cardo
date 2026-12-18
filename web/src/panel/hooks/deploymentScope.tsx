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
import { listAllDeployments } from "@/panel/api";
import type { DeploymentSummary } from "@/shared/api/types";

type DeploymentScopeValue = {
  deployments: DeploymentSummary[];
  depId: string | null;
  loading: boolean;
  error: unknown;
  setDep: (id: string) => void;
};

const DeploymentScopeContext = createContext<DeploymentScopeValue | null>(null);

/**
 * Gateway instance scope for every gateway page. The URL is the source of truth
 * (`?dep=`), so a gateway view is always shareable and the top-bar selector never
 * invents a second, hidden scope.
 */
export function DeploymentScopeProvider({
  enabled,
  children,
}: {
  enabled: boolean;
  children: ReactNode;
}) {
  const [params, setParams] = useSearchParams();

  const deployments = useQuery({
    queryKey: ["gateway-deployments", "scope"],
    queryFn: listAllDeployments,
    enabled,
    staleTime: 15_000,
  });

  const deploymentList = deployments.data ?? [];
  const depParam = params.get("dep");
  const depId = depParam
    ? (deploymentList.some((item) => item.id === depParam) ? depParam : null)
    : (deploymentList[0]?.id ?? null);

  useEffect(() => {
    if (!enabled || !depId) {
      return;
    }

    const next = new URLSearchParams(params);
    let changed = false;

    if (next.get("dep") !== depId) {
      next.set("dep", depId);
      changed = true;
    }

    if (next.has("env")) {
      next.delete("env");
      changed = true;
    }

    if (changed) {
      setParams(next, { replace: true });
    }
  }, [depId, enabled, params, setParams]);

  const setDep = useCallback(
    (id: string) => {
      const next = new URLSearchParams(params);
      next.set("dep", id);
      next.delete("env");
      setParams(next, { replace: true });
    },
    [params, setParams],
  );

  const value = useMemo<DeploymentScopeValue>(
    () => ({
      deployments: deploymentList,
      depId,
      loading: deployments.isLoading,
      error: deployments.error,
      setDep,
    }),
    [deploymentList, deployments.error, deployments.isLoading, depId, setDep],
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
