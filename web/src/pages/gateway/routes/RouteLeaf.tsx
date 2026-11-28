import type { GatewayRoute } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import { pluginCopy } from "../shared/plugins/copy/catalog";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function RouteLeaf({
  route,
  canWrite,
  onEdit,
  onDelete,
}: {
  route: GatewayRoute;
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const plugins = Object.keys(route.plugins);
  const pluginTitle = (name: string) => {
    const entry = pluginCopy[name];
    return entry ? entry[lang].title : name;
  };
  const stream = route.kind === "stream";
  const binding = route.consumerBinding;
  const methodScopes = Object.entries(route.methodScopes)
    .map(([method, scopes]) => `${method}: ${scopes.join(" ")}`)
    .join(" · ");

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.routes.leafRecord")} · ${route.id.slice(0, 8)}`}
      title={route.name}
      subtitle={
        stream
          ? `${route.applicationName} · :${route.serverPort ?? "—"}`
          : `${route.applicationName} · ${route.paths.map((path) => path.value).join(", ")}`
      }
      status={{ status: route.enabled ? "active" : "disabled" }}
      footerLeft={t("gateway.routes.title")}
      footerRight={formatDateTime(route.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.routes.form.kind")}</dt>
          <dd>{labels.routeKind(route.kind)}</dd>
        </div>
        <div>
          <dt>{t("gateway.routes.form.protection")}</dt>
          <dd>{labels.protection(route.protection)}</dd>
        </div>
        <div>
          <dt>{t("gateway.routes.table.upstream")}</dt>
          <dd>{route.upstreamClusterName}</dd>
        </div>
        <div>
          <dt>{t("gateway.routes.form.priority")}</dt>
          <dd className="tnum">{route.priority}</dd>
        </div>

        {stream ? (
          <>
            <div>
              <dt>{t("gateway.routes.form.serverAddr")}</dt>
              <dd className="tnum">{route.serverAddr ?? "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.serverPort")}</dt>
              <dd className="tnum">{route.serverPort ?? "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.remoteAddr")}</dt>
              <dd>{route.remoteAddr ?? "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.sniMode")}</dt>
              <dd>{route.sni ?? (route.snis.length ? route.snis.join(", ") : "—")}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.tlsPassthrough")}</dt>
              <dd>{route.tlsPassthrough ? t("common.enabled") : t("common.disabled")}</dd>
            </div>
          </>
        ) : (
          <>
            <div>
              <dt>{t("gateway.routes.form.hosts")}</dt>
              <dd>{route.hosts.join(", ") || "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.methods")}</dt>
              <dd>{route.methods.join(", ") || "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.remoteAddrs")}</dt>
              <dd>{route.remoteAddrs.join(", ") || "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.websocket")}</dt>
              <dd>{route.enableWebsocket ? t("common.enabled") : t("common.disabled")}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.vars")}</dt>
              <dd className="tnum">
                {route.vars.map((item) => `${item.subject} ${item.operator} ${item.values.join(" ")}`).join(" · ")
                  || "—"}
              </dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.methodScopes")}</dt>
              <dd className="tnum">{methodScopes || "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.consumerBinding")}</dt>
              <dd>
                {binding
                  ? binding.consumerGroupName ?? binding.consumerNames.join(", ")
                  : "—"}
              </dd>
            </div>
            <div>
              <dt>{t("gateway.routes.form.trafficSplit")}</dt>
              <dd className="tnum">{route.trafficSplit.rules.length}</dd>
            </div>
          </>
        )}

      </dl>

      {route.warnings.length > 0 ? (
        <div className="notice" role="status">
          <b>{t("gateway.routes.warnings")}</b>
          <ul>
            {route.warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        </div>
      ) : null}

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <AdvancedPatchButton
            deploymentId={route.deploymentId}
            kind={stream ? "stream_route" : "route"}
            resourceId={route.id}
          />
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <h3>{t("gateway.routes.pluginsTitle")}</h3>
      {plugins.length === 0 ? (
        <p className="hint">{t("gateway.routes.pluginsEmpty")}</p>
      ) : (
        <ul className="leaf-refs">
          {plugins.map((plugin) => (
            <li key={plugin} className="ref ref--medium">
              <i aria-hidden="true" />
              <span>{pluginTitle(plugin)}</span>
              <b>
                {t("gateway.routes.pluginFields", {
                  count: Object.keys(route.plugins[plugin] as Record<string, unknown>).length,
                })}
              </b>
            </li>
          ))}
        </ul>
      )}
    </DetailLeaf>
  );
}
