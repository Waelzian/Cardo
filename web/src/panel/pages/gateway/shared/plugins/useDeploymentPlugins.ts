import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";
import { errorMessage, pluginCatalogApi } from "@/panel/api";
import { parseSchema, type PluginJsonSchema } from "./pluginModel";

export const STREAM_PREFIX = "stream:";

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
          .filter((item) => !item.name.startsWith(STREAM_PREFIX))
          .map((item) => [item.name, parseSchema(item.schema)]),
      ),
    [schemas.data],
  );

  const streamSchemas = useMemo<Record<string, PluginJsonSchema | null>>(
    () =>
      Object.fromEntries(
        (schemas.data ?? [])
          .filter((item) => item.name.startsWith(STREAM_PREFIX))
          .map((item) => [
            item.name.slice(STREAM_PREFIX.length),
            parseSchema(item.schema),
          ]),
      ),
    [schemas.data],
  );

  const failure = catalog.error ?? schemas.error;

  return {
    catalog: catalog.data ?? null,
    httpSchemas,
    streamSchemas,
    schemaList: schemas.data ?? [],
    loading: catalog.isLoading || schemas.isLoading,
    error: failure ? errorMessage(failure) : null,
    probed: catalog.data ? catalog.data.updatedAt !== null : false,
  };
}
