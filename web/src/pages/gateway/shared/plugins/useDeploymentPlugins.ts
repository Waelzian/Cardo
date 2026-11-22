import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";
import { pluginCatalogApi } from "@/api";
import { parseSchema, type PluginJsonSchema } from "./pluginModel";

/** Deployment plugin catalog (typed + schema-driven) and parsed JSON schemas. */
export function useDeploymentPlugins(deploymentId: string | null) {
  const catalog = useQuery({
    queryKey: ["gateway-plugin-catalog", deploymentId],
    queryFn: () => pluginCatalogApi.deployment(deploymentId!),
    enabled: Boolean(deploymentId),
    staleTime: 120_000,
  });

  const schemas = useQuery({
    queryKey: ["gateway-plugin-schemas", deploymentId],
    queryFn: () => pluginCatalogApi.schemas(deploymentId!),
    enabled: Boolean(deploymentId),
    staleTime: 120_000,
  });

  const httpSchemas = useMemo<Record<string, PluginJsonSchema | null>>(
    () =>
      Object.fromEntries(
        (schemas.data ?? [])
          .filter((item) => !item.name.startsWith("stream/"))
          .map((item) => [item.name, parseSchema(item.schema)]),
      ),
    [schemas.data],
  );

  const streamSchemas = useMemo<Record<string, PluginJsonSchema | null>>(
    () =>
      Object.fromEntries(
        (schemas.data ?? [])
          .filter((item) => item.name.startsWith("stream/"))
          .map((item) => [item.name.slice("stream/".length), parseSchema(item.schema)]),
      ),
    [schemas.data],
  );

  return {
    catalog: catalog.data ?? null,
    httpSchemas,
    streamSchemas,
    schemaList: schemas.data ?? [],
    loading: catalog.isLoading || schemas.isLoading,
  };
}
