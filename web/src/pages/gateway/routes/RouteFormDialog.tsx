import { useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import {
  ApiError,
  consumerGroupsApi,
  consumersApi,
  errorMessage,
  fieldError,
  gatewayResourcesApi,
  routesApi,
} from "@/api";
import type { GatewayApplication, GatewayRoute, UpstreamCluster } from "@/api/types";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { PluginEditor } from "../shared/plugins/PluginEditor";
import { filterByPosition, unavailableConfigured } from "../shared/plugins/pluginModel";
import { useDeploymentPlugins } from "../shared/plugins/useDeploymentPlugins";
import { RouteBasicsFields } from "./form/RouteBasicsFields";
import { RouteFormRail, type RouteSection, type RouteSectionKey } from "./form/RouteFormRail";
import { RouteMatchFields } from "./form/RouteMatchFields";
import { RouteProtectionFields } from "./form/RouteProtectionFields";
import { RouteStreamFields } from "./form/RouteStreamFields";
import { RouteTrafficSplitFields } from "./form/RouteTrafficSplitFields";
import {
  buildRoutePayload,
  clusterFitsKind,
  conditionRowIncomplete,
  initialRouteForm,
  splitList,
  unmappedScopeMethods,
  type RouteFormState,
} from "./form/routeFormModel";

export function RouteFormDialog({
  deploymentId,
  route,
  applications,
  clusters,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  route: GatewayRoute | null;
  applications: GatewayApplication[];
  clusters: UpstreamCluster[];
  onClose: () => void;
  onSaved: (route: GatewayRoute) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [state, setState] = useState<RouteFormState>(() =>
    initialRouteForm(route, {
      applicationId: applications[0]?.id ?? "",
      clusterId: clusters[0]?.id ?? "",
    }),
  );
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
      notify("success", t(route ? "gateway.routes.updated" : "gateway.routes.created"));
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

  return (
    <Modal
      title={t(route ? "gateway.routes.form.edit" : "gateway.routes.form.create")}
      xl
      tall
      bodyClassName="modal-body--split"
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={disabled}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-shell">
        <RouteFormRail
          sections={sections}
          active={activeSection}
          ariaLabel={t("gateway.routes.form.sections")}
          needsFixLabel={t("gateway.routes.form.needsFix")}
          onSelect={setActiveSection}
        />

        <div className={`form-pane${activeSection === "plugins" ? " form-pane--fill" : ""}`}>
          <div
            className={`form-section-pane${activeSection === "basics" ? "" : " is-hidden"}`}
          >
            <RouteBasicsFields
              state={state}
              patch={patch}
              applications={applications}
              nameError={fieldError(error, "name")}
            />
          </div>

          {isStream ? (
            <div
              className={`form-section-pane${activeSection === "stream" ? "" : " is-hidden"}`}
            >
              <RouteStreamFields state={state} patch={patch} />
            </div>
          ) : (
            <>
              <div
                className={`form-section-pane${activeSection === "match" ? "" : " is-hidden"}`}
              >
                <RouteMatchFields state={state} patch={patch} varsInvalid={varsInvalid} />
              </div>

              <div
                className={`form-section-pane${activeSection === "protection" ? "" : " is-hidden"}`}
              >
                <RouteProtectionFields
                  state={state}
                  patch={patch}
                  scopeOptions={scopeOptions}
                  hasResource={Boolean(application?.resourceIdentifier)}
                  consumers={enabledConsumers}
                  groups={enabledGroups}
                />
              </div>

              <div
                className={`form-section-pane${activeSection === "traffic" ? "" : " is-hidden"}`}
              >
                <RouteTrafficSplitFields
                  state={state}
                  patch={patch}
                  clusters={clusters}
                  primaryClusters={primaryClusters}
                />
              </div>
            </>
          )}

          <div
            className={`form-section-pane form-section-pane--fill${
              activeSection === "plugins" ? "" : " is-hidden"
            }`}
          >
            <PluginEditor
              typed={typedPlugins}
              schemaPlugins={schemaPlugins}
              schemas={isStream ? streamSchemas : httpSchemas}
              value={state.plugins}
              onChange={(plugins) => patch({ plugins })}
              onJsonErrorChange={setPluginJsonErrors}
              context={context}
              unavailable={unavailable}
              catalog={{ loading: pluginsLoading, error: pluginsError, probed }}
              serverErrors={pluginServerErrors}
              onClearSecretsChange={setClearSecrets}
            />
          </div>
        </div>
      </div>
    </Modal>
  );
}
