import { useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  ApiError,
  consumerGroupsApi,
  consumersApi,
  errorMessage,
  gatewayResourcesApi,
  routesApi,
} from "@/panel/api";
import type { GatewayApplication, GatewayRoute, UpstreamCluster } from "@/shared/api/types";
import { useSession } from "@/panel/hooks/panelSession";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { filterByPosition, unavailableConfigured } from "../shared/plugins/pluginModel";
import { useDeploymentPlugins } from "../shared/plugins/useDeploymentPlugins";
import type { RouteSection, RouteSectionKey } from "./form/RouteFormRail";
import {
  buildRoutePayload,
  clusterFitsKind,
  conditionRowIncomplete,
  initialRouteForm,
  routeAuthPlane,
  splitList,
  unmappedScopeMethods,
  type RouteFormState,
} from "./form/routeFormModel";

export function useRouteForm({
  deploymentId,
  identityMode,
  route,
  applications,
  clusters,
  onSaved,
}: {
  deploymentId: string;
  identityMode: "cardo" | "native" | "hybrid";
  route: GatewayRoute | null;
  applications: GatewayApplication[];
  clusters: UpstreamCluster[];
  onSaved: (route: GatewayRoute) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const { user } = useSession();
  const canPublish = hasPermission(user, "gateway.publish");
  const [state, setState] = useState<RouteFormState>(() => {
    const initial = initialRouteForm(route, {
      applicationId: applications[0]?.id ?? "",
      clusterId: clusters[0]?.id ?? "",
    });

    return !route && identityMode === "native" && initial.protection === "bearer"
      ? { ...initial, protection: "native" }
      : initial;
  });
  const [error, setError] = useState<unknown>(null);
  const [pluginJsonErrors, setPluginJsonErrors] = useState(false);
  const [pluginServerErrors, setPluginServerErrors] =
    useState<Record<string, string[]> | null>(null);
  const [clearSecrets, setClearSecrets] = useState<string[]>([]);
  const [activeSection, setActiveSection] = useState<RouteSectionKey>("basics");
  const patch = (value: Partial<RouteFormState>) =>
    setState((current) => ({ ...current, ...value }));

  const resources = useQuery({
    queryKey: ["gateway-resources"],
    queryFn: gatewayResourcesApi.list,
    staleTime: 60_000,
  });
  const consumers = useQuery({
    queryKey: ["gateway-consumers", "options", deploymentId],
    queryFn: () => consumersApi.list(deploymentId, { pageSize: 100 }),
    enabled: Boolean(deploymentId),
    staleTime: 30_000,
  });
  const groups = useQuery({
    queryKey: ["gateway-consumer-groups", "options", deploymentId],
    queryFn: () => consumerGroupsApi.list(deploymentId, { pageSize: 100 }),
    enabled: Boolean(deploymentId),
    staleTime: 30_000,
  });
  const { catalog, httpSchemas, streamSchemas, loading: pluginsLoading, error: pluginsError, probed } =
    useDeploymentPlugins(deploymentId);

  const primaryClusters = clusters.filter((cluster) =>
    clusterFitsKind(cluster.scheme, state.kind),
  );

  useEffect(() => {
    if (primaryClusters.length === 0) {
      return;
    }

    if (!primaryClusters.some((cluster) => cluster.id === state.upstreamClusterId)) {
      setState((current) => ({ ...current, upstreamClusterId: primaryClusters[0].id }));
    }
  }, [primaryClusters, state.upstreamClusterId]);

  const enabledConsumers = (consumers.data?.items ?? []).filter((item) => item.enabled);
  const enabledGroups = (groups.data?.items ?? []).filter((item) => item.enabled);

  const application = applications.find((item) => item.id === state.applicationId);
  const catalogResource = resources.data?.find(
    (item) => item.identifier === application?.resourceIdentifier,
  );
  const scopeOptions = catalogResource?.scopes ?? [];
  const clusterScheme =
    clusters.find((item) => item.id === state.upstreamClusterId)?.scheme ?? "http";
  const isStream = state.kind === "stream";
  const position = isStream ? "stream" : "route";
  const context = {
    position,
    apiKey: state.protection === "api_key",
    upstreamScheme: clusterScheme,
    plane: routeAuthPlane(state.protection),
  };
  const typedPlugins = filterByPosition(catalog?.typed ?? [], position);
  const schemaPlugins = filterByPosition(catalog?.schemaDriven ?? [], position);
  const unavailable = pluginsLoading || !probed
    ? {}
    : unavailableConfigured(state.plugins, [...typedPlugins, ...schemaPlugins], context);
  const hasUnavailable = Object.keys(unavailable).length > 0;

  const hasScopes = Object.values(state.methodScopes).some((scopes) => scopes.length > 0);
  const scopeGap = unmappedScopeMethods(state);
  const bindingMissing =
    state.protection === "api_key"
    && (state.bindingMode === "consumer"
      ? state.consumerIds.length === 0
      : !state.consumerGroupId);
  const splitInvalid = !isStream && state.splitRules.some((rule) => {
    const conditionsValid =
      rule.conditions.length > 0
      && rule.conditions.every(
        (condition) => condition.subject.trim() && splitList(condition.values).length > 0,
      );
    const weight = rule.targets.reduce((sum, target) => sum + (target.weight || 0), 0);
    return !conditionsValid || rule.targets.length === 0 || rule.targets.some((target) => target.weight < 0) || weight <= 0;
  });
  const streamPortInvalid = isStream && (state.serverPort < 1 || state.serverPort > 65535);
  const pathsInvalid = !isStream && state.paths.every((path) => !path.value.trim());
  const varsInvalid = !isStream && state.vars.some(conditionRowIncomplete);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        ...buildRoutePayload(state),
        clearPluginSecrets: clearSecrets,
      };

      return route
        ? routesApi.update(route.id, { ...payload, version: route.version ?? "" })
        : routesApi.create(deploymentId, payload);
    },
    onSuccess: (saved) => {
      notify("success", t("gateway.draft.saved"), canPublish ? {
        label: t("gateway.draft.goPublish"),
        onClick: () => navigate(`/gateway/releases?dep=${deploymentId}`),
      } : undefined);
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      setPluginServerErrors(err instanceof ApiError ? (err.fieldErrors ?? null) : null);
      notify("error", errorMessage(err));
    },
  });

  const disabled =
    mutation.isPending
    || !state.name.trim()
    || !state.applicationId
    || !state.upstreamClusterId
    || pathsInvalid
    || varsInvalid
    || streamPortInvalid
    || splitInvalid
    || pluginJsonErrors
    || hasUnavailable
    || (state.protection === "bearer" && !isStream && !application?.resourceIdentifier)
    || (state.protection === "bearer" && hasScopes && (state.methods.length === 0 || scopeGap.length > 0))
    || bindingMissing;

  const basicsInvalid = !state.name.trim() || !state.applicationId || !state.upstreamClusterId;
  const protectionInvalid =
    bindingMissing
    || (state.protection === "bearer" && !isStream && !application?.resourceIdentifier)
    || (state.protection === "bearer" && hasScopes && (state.methods.length === 0 || scopeGap.length > 0));
  const sections: RouteSection[] = isStream
    ? [
      { key: "basics", labelKey: "gateway.routes.form.basics", flag: basicsInvalid },
      { key: "stream", labelKey: "gateway.routes.form.streamSection", flag: streamPortInvalid },
      {
        key: "plugins",
        labelKey: "gateway.routes.form.pluginsSection",
        flag: pluginJsonErrors || hasUnavailable,
      },
    ]
    : [
      { key: "basics", labelKey: "gateway.routes.form.basics", flag: basicsInvalid },
      {
        key: "match",
        labelKey: "gateway.routes.form.matching",
        flag: pathsInvalid || varsInvalid,
      },
      {
        key: "protection",
        labelKey: "gateway.routes.form.protectionSection",
        flag: protectionInvalid,
      },
      {
        key: "traffic",
        labelKey: "gateway.routes.form.upstreamSection",
        flag: splitInvalid,
      },
      {
        key: "plugins",
        labelKey: "gateway.routes.form.pluginsSection",
        flag: pluginJsonErrors || hasUnavailable,
      },
    ];

  return {
    state, patch, error, activeSection, setActiveSection, sections, disabled, varsInvalid,
    isStream, scopeOptions, primaryClusters, enabledConsumers, enabledGroups,
    hasResource: Boolean(application?.resourceIdentifier),
    pending: mutation.isPending,
    save: mutation.mutate,
    pluginEditorProps: {
      typed: typedPlugins,
      schemaPlugins,
      schemas: isStream ? streamSchemas : httpSchemas,
      value: state.plugins,
      onChange: (plugins: RouteFormState["plugins"]) => patch({ plugins }),
      onJsonErrorChange: setPluginJsonErrors,
      context,
      unavailable,
      catalog: { loading: pluginsLoading, error: pluginsError, probed },
      serverErrors: pluginServerErrors,
      onClearSecretsChange: setClearSecrets,
    },
  };
}
