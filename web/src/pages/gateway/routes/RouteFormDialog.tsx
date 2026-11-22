import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import {
  errorMessage,
  fieldError,
  gatewayResourcesApi,
  pluginCatalogApi,
  routesApi,
} from "@/api";
import type { GatewayApplication, GatewayRoute, UpstreamCluster } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { RouteFormPlugins, cleanPlugins, type PluginValues } from "./RouteFormPlugins";

const METHODS = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];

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
  const [applicationId, setApplicationId] = useState(
    route?.applicationId ?? applications[0]?.id ?? "",
  );
  const [name, setName] = useState(route?.name ?? "");
  const [description, setDescription] = useState(route?.description ?? "");
  const [path, setPath] = useState(route?.path ?? "/");
  const [pathType, setPathType] = useState(route?.pathType ?? "prefix");
  const [hosts, setHosts] = useState(route?.hosts.join(", ") ?? "");
  const [methods, setMethods] = useState(route?.methods ?? []);
  const [priority, setPriority] = useState(route?.priority ?? 0);
  const [protection, setProtection] = useState(route?.protection ?? "bearer");
  const [scopes, setScopes] = useState<string[]>(route?.requiredScopes ?? []);
  const [upstreamClusterId, setUpstreamClusterId] = useState(
    route?.upstreamClusterId ?? clusters[0]?.id ?? "",
  );
  const [enabled, setEnabled] = useState(route?.enabled ?? true);
  const [plugins, setPlugins] = useState<PluginValues>(
    (route?.plugins as PluginValues | undefined) ?? {},
  );
  const [error, setError] = useState<unknown>(null);

  const catalog = useQuery({
    queryKey: ["gateway-plugin-catalog"],
    queryFn: pluginCatalogApi.get,
    staleTime: 300_000,
  });
  const resources = useQuery({
    queryKey: ["gateway-resources"],
    queryFn: gatewayResourcesApi.list,
    staleTime: 60_000,
  });

  const application = applications.find((item) => item.id === applicationId);
  const catalogResource = resources.data?.find(
    (item) => item.identifier === application?.resourceIdentifier,
  );

  const scopeOptions = catalogResource?.scopes ?? [];

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        applicationId,
        name: name.trim(),
        description: description.trim() || null,
        hosts: hosts.split(/[\s,]+/).map((item) => item.trim()).filter(Boolean),
        path: path.trim(),
        pathType,
        methods,
        priority,
        protection,
        requiredScopes: protection === "public" ? [] : scopes,
        upstreamClusterId,
        plugins: cleanPlugins(plugins),
        enabled,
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
      notify("error", errorMessage(err));
    },
  });

  const toggleMethod = (method: string, checked: boolean) => {
    if (scopes.length > 0) {
      setMethods(checked ? [method] : []);
      return;
    }

    setMethods((current) =>
      checked ? [...new Set([...current, method])] : current.filter((item) => item !== method),
    );
  };

  return (
    <Modal
      title={t(route ? "gateway.routes.form.edit" : "gateway.routes.form.create")}
      wide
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
            disabled={
              mutation.isPending
              || !name.trim()
              || !path.trim()
              || !applicationId
              || !upstreamClusterId
              || (protection === "bearer" && !application?.resourceIdentifier)
              || (protection === "bearer" && scopes.length > 0 && methods.length !== 1)
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field label={t("gateway.routes.form.application")} htmlFor="gateway-route-app">
          <div className="field">
            <select
              id="gateway-route-app"
              value={applicationId}
              onChange={(event) => setApplicationId(event.target.value)}
            >
              {applications.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <Field
          label={t("common.name")}
          htmlFor="gateway-route-name"
          error={fieldError(error, "name")}
        >
          <div className="field">
            <input
              id="gateway-route-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="gateway-route-description">
          <div className="field">
            <input
              id="gateway-route-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.path")}
          htmlFor="gateway-route-path"
          error={fieldError(error, "path")}
        >
          <div className="field">
            <input
              id="gateway-route-path"
              value={path}
              onChange={(event) => setPath(event.target.value)}
              placeholder="/api/orders"
            />
          </div>
        </Field>

        <Field label={t("gateway.routes.form.pathType")} htmlFor="gateway-route-path-type">
          <div className="field">
            <select
              id="gateway-route-path-type"
              value={pathType}
              onChange={(event) => setPathType(event.target.value)}
            >
              <option value="prefix">{t("gateway.routes.form.prefix")}</option>
              <option value="exact">{t("gateway.routes.form.exact")}</option>
            </select>
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.hosts")}
          htmlFor="gateway-route-hosts"
          hint={t("gateway.routes.form.hostsHint")}
        >
          <div className="field">
            <input
              id="gateway-route-hosts"
              value={hosts}
              onChange={(event) => setHosts(event.target.value)}
              placeholder="api.example.com, *.example.com"
            />
          </div>
        </Field>

        <Field label={t("gateway.routes.form.priority")} htmlFor="gateway-route-priority">
          <div className="field">
            <input
              id="gateway-route-priority"
              type="number"
              value={priority}
              onChange={(event) => setPriority(Number(event.target.value) || 0)}
            />
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.methods")}
          htmlFor="gateway-route-methods"
          hint={t("gateway.routes.form.methodsHint")}
        >
          <div className="check-group" id="gateway-route-methods">
            {METHODS.map((method) => (
              <label className="check" key={method}>
                <input
                  type="checkbox"
                  checked={methods.includes(method)}
                  onChange={(event) => toggleMethod(method, event.target.checked)}
                />
                <span>{method}</span>
              </label>
            ))}
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.protection")}
          htmlFor="gateway-route-protection"
          hint={
            protection === "bearer"
              ? t("gateway.routes.form.bearerHint")
              : t("gateway.routes.form.publicHint")
          }
        >
          <div className="field">
            <select
              id="gateway-route-protection"
              value={protection}
              onChange={(event) => {
                setProtection(event.target.value);
                if (event.target.value === "public") {
                  setScopes([]);
                }
              }}
            >
              <option value="bearer">bearer</option>
              <option value="public">public</option>
            </select>
          </div>
        </Field>

        {protection === "bearer" ? (
          <Field
            label={t("gateway.routes.form.scopes")}
            htmlFor="gateway-route-scopes"
            hint={t("gateway.routes.form.scopesHint")}
            error={
              protection === "bearer" && scopes.length > 0 && methods.length !== 1
                ? t("gateway.routes.form.methodConstraint")
                : null
            }
          >
            <div className="check-group" id="gateway-route-scopes">
              {scopeOptions.length === 0 ? (
                <span className="hint">{t("gateway.applications.form.resourceHint")}</span>
              ) : (
                scopeOptions.map((scope) => (
                  <label className="check" key={scope}>
                    <input
                      type="checkbox"
                      checked={scopes.includes(scope)}
                      onChange={(event) => {
                        const next = event.target.checked
                          ? [...scopes, scope]
                          : scopes.filter((item) => item !== scope);
                        setScopes(next);
                        if (next.length > 0 && methods.length > 1) {
                          setMethods(methods.slice(0, 1));
                        }
                      }}
                    />
                    <span>{scope}</span>
                  </label>
                ))
              )}
            </div>
          </Field>
        ) : null}

        <Field label={t("gateway.routes.form.upstream")} htmlFor="gateway-route-cluster">
          <div className="field">
            <select
              id="gateway-route-cluster"
              value={upstreamClusterId}
              onChange={(event) => setUpstreamClusterId(event.target.value)}
            >
              {clusters.map((cluster) => (
                <option key={cluster.id} value={cluster.id}>
                  {cluster.name}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <label className="check">
          <input
            type="checkbox"
            checked={enabled}
            onChange={(event) => setEnabled(event.target.checked)}
          />
          <span>{t("gateway.routes.form.enabled")}</span>
        </label>
      </div>

      <h3 className="form-section">{t("gateway.routes.form.pluginsSection")}</h3>
      <RouteFormPlugins
        plugins={catalog.data?.plugins ?? []}
        value={plugins}
        onChange={setPlugins}
      />
    </Modal>
  );
}
