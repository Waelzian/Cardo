import { ArrowUpRight } from "lucide-react";
import { Link } from "react-router-dom";
import type { GatewayRoute } from "@/shared/api/types";
import { StatusBadge, Tag } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { pluginCopy } from "../shared/plugins/copy/catalog";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { MetaRow, StageHeader } from "./RoutePipelineParts";

export function RouteEntryStage({ route }: { route: GatewayRoute }) {
  const { t } = useI18n();
  const stream = route.kind === "stream";
  const streamSni = route.sni ?? (route.snis.length > 0 ? route.snis.join(", ") : "*");

  return (
    <article className="routes-pipeline-stage">
      <StageHeader
        step="01"
        title={t("gateway.routes.pipeline.entry")}
        kicker={t("gateway.routes.pipeline.entryKicker")}
      />
      <dl className="routes-pipeline-meta">
        {stream ? (
          <>
            <MetaRow label={t("gateway.routes.form.serverAddr")}>
              <code>{route.serverAddr || "*"}:{route.serverPort ?? "—"}</code>
            </MetaRow>
            <MetaRow label={t("gateway.routes.form.sniMode")}>{streamSni}</MetaRow>
            <MetaRow label={t("gateway.routes.pipeline.tls")}>
              <StatusBadge tone={route.tlsPassthrough ? "info" : "neutral"}>
                {t(route.tlsPassthrough
                  ? "gateway.routes.pipeline.tlsPassthroughOn"
                  : "gateway.routes.pipeline.tlsPassthroughOff")}
              </StatusBadge>
            </MetaRow>
            <MetaRow label={t("gateway.routes.form.remoteAddr")}>{route.remoteAddr || "—"}</MetaRow>
          </>
        ) : (
          <>
            <MetaRow label={t("gateway.routes.form.hosts")}>
              {route.hosts.length > 0 ? route.hosts.map((host) => <Tag key={host} mono>{host}</Tag>) : "*"}
            </MetaRow>
            <MetaRow label={t("gateway.routes.form.paths")}>
              {route.paths.length > 0
                ? route.paths.map((item, index) => (
                    <Tag key={`${item.value}-${index}`} mono>{item.type}: {item.value}</Tag>
                  ))
                : "/*"}
            </MetaRow>
            <MetaRow label={t("gateway.routes.pipeline.methods")}>
              {route.methods.length > 0
                ? route.methods.map((method) => <Tag key={method} mono tone="info">{method}</Tag>)
                : "ALL"}
              <Tag mono>{`P${route.priority}`}</Tag>
            </MetaRow>
            {route.remoteAddrs.length > 0 ? (
              <MetaRow label={t("gateway.routes.pipeline.remoteAddrs")}>
                {route.remoteAddrs.map((addr) => <Tag key={addr} mono>{addr}</Tag>)}
              </MetaRow>
            ) : null}
            {route.vars.length > 0 ? (
              <MetaRow label={t("gateway.routes.pipeline.vars")}>
                {route.vars.map((item, index) => (
                  <Tag key={index} mono>{`${item.subject} ${item.operator} ${item.values.join(" ")}`}</Tag>
                ))}
              </MetaRow>
            ) : null}
          </>
        )}
      </dl>
    </article>
  );
}

export function RouteAuthStage({ route }: { route: GatewayRoute }) {
  const { t } = useI18n();
  const labels = useGatewayLabels();
  const scopes = Object.entries(route.methodScopes);
  const binding = route.consumerBinding;

  return (
    <article className="routes-pipeline-stage">
      <StageHeader
        step="02"
        title={t("gateway.routes.pipeline.auth")}
        kicker={t("gateway.routes.pipeline.authKicker")}
      />
      <div className="routes-pipeline-callout">
        <StatusBadge tone={route.protection === "anonymous" ? "neutral" : "info"}>
          {labels.protection(route.protection)}
        </StatusBadge>
        {scopes.length > 0 ? (
          <span>{t("gateway.routes.pipeline.methodScopeCount", { count: scopes.length })}</span>
        ) : null}
      </div>
      {scopes.length > 0 ? (
        <div className="routes-pipeline-chips">
          {scopes.map(([method, values]) => (
            <Tag key={method} mono tone="info">{`${method}: ${values.join(" ") || "*"}`}</Tag>
          ))}
        </div>
      ) : null}
      {binding ? (
        <dl className="routes-pipeline-meta">
          {binding.consumerGroupName ? (
            <MetaRow label={t("gateway.routes.pipeline.consumerGroup")}>{binding.consumerGroupName}</MetaRow>
          ) : null}
          {binding.consumerNames.length > 0 ? (
            <MetaRow label={t("gateway.routes.pipeline.consumerNames")}>
              {binding.consumerNames.map((name) => <Tag key={name}>{name}</Tag>)}
            </MetaRow>
          ) : null}
        </dl>
      ) : (
        <p className="f-field__hint">{t("gateway.routes.pipeline.noConsumer")}</p>
      )}
      <Link className="routes-pipeline-link" to="/gateway/consumers">
        {t("gateway.routes.pipeline.openConsumers")}<ArrowUpRight size={14} aria-hidden="true" />
      </Link>
    </article>
  );
}

export function RoutePluginStage({ route }: { route: GatewayRoute }) {
  const { t, lang } = useI18n();
  const entries = Object.entries(route.plugins);

  return (
    <article className="routes-pipeline-stage">
      <StageHeader
        step="03"
        title={t("gateway.routes.pipeline.plugins")}
        kicker={t("gateway.routes.pipeline.pluginsKicker")}
      />
      {entries.length === 0 ? (
        <p className="f-field__hint">{t("gateway.routes.pipeline.noPlugins")}</p>
      ) : (
        <ol className="routes-pipeline-plugins">
          {entries.map(([name, config], index) => {
            const title = pluginCopy[name]?.[lang].title ?? name;
            const configObject = config && typeof config === "object" ? config as Record<string, unknown> : null;
            const configKeys = configObject ? Object.keys(configObject) : [];
            return (
              <li key={name}>
                <span className="routes-pipeline-plugin__order">{index + 1}</span>
                <div>
                  <strong>{title}</strong>
                  <small>{t("gateway.routes.pipeline.pluginFields", { count: configKeys.length })}</small>
                  {configKeys.length > 0 ? (
                    <div className="routes-pipeline-chips">
                      {configKeys.slice(0, 4).map((key) => <Tag key={key} mono>{key}</Tag>)}
                      {configKeys.length > 4 ? <Tag mono>+{configKeys.length - 4}</Tag> : null}
                    </div>
                  ) : null}
                </div>
              </li>
            );
          })}
        </ol>
      )}
    </article>
  );
}
