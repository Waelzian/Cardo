import type { GatewayRoute } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { pluginCopy } from "../shared/plugins/copy/catalog";

export function RoutePipelineView({ route }: { route: GatewayRoute }) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const plugins = Object.keys(route.plugins);
  const pluginTitle = (name: string) => pluginCopy[name]?.[lang].title ?? name;
  const stream = route.kind === "stream";
  const scopeCount = Object.keys(route.methodScopes).length;

  return (
    <WorkspaceSection title={t("gateway.routes.pipeline.title")}>
      <div className="routes-pipeline">
        <div className="routes-pipeline-stage">
          <div className="routes-pipeline-stage__head">
            <span className="routes-pipeline-stage__step">01</span>
            <h3>{t("gateway.routes.pipeline.entry")}</h3>
          </div>
          {stream ? (
            <>
              <p className="mono">{route.serverAddr || "*"}:{route.serverPort ?? "—"}</p>
              <p className="f-field__hint">
                {route.sni ?? (route.snis.length > 0 ? route.snis.join(", ") : "*")}
                {route.tlsPassthrough ? " · TLS passthrough" : ""}
              </p>
            </>
          ) : (
            <>
              <p className="mono">{route.hosts.join(", ") || "*"}</p>
              <p className="mono">{route.paths.map((p) => p.value).join(", ") || "/*"}</p>
              <p className="f-field__hint">
                {route.methods.join(" ") || "ALL"} · P{route.priority}
              </p>
            </>
          )}
        </div>

        <div className="routes-pipeline-stage">
          <div className="routes-pipeline-stage__head">
            <span className="routes-pipeline-stage__step">02</span>
            <h3>{t("gateway.routes.pipeline.auth")}</h3>
          </div>
          <p><StatusBadge tone={route.protection === "anonymous" ? "neutral" : "info"}>{labels.protection(route.protection)}</StatusBadge></p>
          <p className="f-field__hint">
            {scopeCount > 0
              ? `${scopeCount} method scope(s)`
              : route.consumerBinding
                ? route.consumerBinding.consumerGroupName ?? route.consumerBinding.consumerNames.join(", ")
                : "—"}
          </p>
        </div>

        <div className="routes-pipeline-stage">
          <div className="routes-pipeline-stage__head">
            <span className="routes-pipeline-stage__step">03</span>
            <h3>{t("gateway.routes.pipeline.plugins")}</h3>
          </div>
          {plugins.length === 0 ? (
            <p className="f-field__hint">{t("gateway.routes.pipeline.noPlugins")}</p>
          ) : (
            <p>{plugins.map(pluginTitle).join(" → ")}</p>
          )}
        </div>

        <div className="routes-pipeline-stage">
          <div className="routes-pipeline-stage__head">
            <span className="routes-pipeline-stage__step">04</span>
            <h3>{t("gateway.routes.pipeline.upstream")}</h3>
          </div>
          <p><strong>{route.upstreamClusterName || "—"}</strong></p>
          <p className="f-field__hint">
            {route.trafficSplit.rules.length > 0
              ? `${route.trafficSplit.rules.length} split rule(s)`
              : "100% primary"}
          </p>
        </div>
      </div>
    </WorkspaceSection>
  );
}
