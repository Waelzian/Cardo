import type { GatewayRoute, RoutePayload } from "@/panel/api";
import type { RouteCondition, RouteConsumerBinding } from "@/shared/api/types";
import type { PluginValues } from "../../shared/plugins/pluginModel";
import { toPluginPayload } from "../../shared/plugins/PluginEditor";

export const HTTP_METHODS = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
export const PATH_TYPES = ["exact", "prefix", "regex", "parameterized"];
export const CONDITION_OPERATORS = ["==", "~=", "~~", "~*", "in", "has", "ipmatch"];
export const SSL_PROTOCOLS = ["TLSv1.1", "TLSv1.2", "TLSv1.3"];

export type AuthPlane = "cardo" | "native" | "none";

/** 与后端 RouteAuthPlanes 对齐：保护类型决定认证平面（身份模式已在保存期校验兼容性）。 */
export function routeAuthPlane(protection: string): AuthPlane {
  if (protection === "native") {
    return "native";
  }

  if (protection === "bearer" || protection === "api_key") {
    return "cardo";
  }

  return "none";
}

export type PathRow = { value: string; type: string };
export type ConditionRow = { subject: string; operator: string; values: string };
export type SplitTargetRow = { clusterId: string; weight: number };
export type SplitRuleRow = { conditions: ConditionRow[]; targets: SplitTargetRow[] };

export type RouteFormState = {
  kind: string;
  applicationId: string;
  name: string;
  description: string;
  priority: number;
  enabled: boolean;
  paths: PathRow[];
  hosts: string;
  methods: string[];
  remoteAddrs: string;
  vars: ConditionRow[];
  enableWebsocket: boolean;
  protection: string;
  methodScopes: Record<string, string[]>;
  upstreamClusterId: string;
  splitRules: SplitRuleRow[];
  bindingMode: "" | "consumer" | "group";
  consumerIds: string[];
  consumerGroupId: string;
  serverAddr: string;
  serverPort: number;
  remoteAddr: string;
  sniMode: "none" | "sni" | "snis";
  sni: string;
  snis: string;
  tlsPassthrough: boolean;
  plugins: PluginValues;
};

export const HTTP_ROUTE_SCHEMES = ["http", "https", "grpc", "grpcs", "ws", "wss", "kafka"];
export const STREAM_ROUTE_SCHEMES = ["tcp", "udp", "tls"];

export function clusterFitsKind(scheme: string, kind: string): boolean {
  return kind === "stream"
    ? STREAM_ROUTE_SCHEMES.includes(scheme)
    : HTTP_ROUTE_SCHEMES.includes(scheme);
}

export function emptyCondition(): ConditionRow {
  return { subject: "", operator: "==", values: "" };
}

export function emptyRule(clusterId: string): SplitRuleRow {
  return {
    conditions: [emptyCondition()],
    targets: [{ clusterId, weight: 100 }],
  };
}

function toConditionRows(conditions: RouteCondition[]): ConditionRow[] {
  return conditions.map((condition) => ({
    subject: condition.subject,
    operator: condition.operator,
    values: condition.values.join(", "),
  }));
}

export function initialRouteForm(
  route: GatewayRoute | null,
  defaults: { applicationId: string; clusterId: string },
): RouteFormState {
  const binding: RouteConsumerBinding | null = route?.consumerBinding ?? null;

  return {
    kind: route?.kind ?? "http",
    applicationId: route?.applicationId ?? defaults.applicationId,
    name: route?.name ?? "",
    description: route?.description ?? "",
    priority: route?.priority ?? 0,
    enabled: route?.enabled ?? true,
    paths: route?.paths?.length
      ? route.paths.map((path) => ({ value: path.value, type: path.type }))
      : [{ value: "/", type: "prefix" }],
    hosts: route?.hosts.join(", ") ?? "",
    methods: route?.methods ?? [],
    remoteAddrs: route?.remoteAddrs.join(", ") ?? "",
    vars: toConditionRows(route?.vars ?? []),
    enableWebsocket: route?.enableWebsocket ?? false,
    protection: route?.protection ?? "bearer",
    methodScopes: route?.methodScopes
      ? Object.fromEntries(
          Object.entries(route.methodScopes).map(([method, scopes]) => [method, [...scopes]]),
        )
      : {},
    upstreamClusterId: route?.upstreamClusterId ?? defaults.clusterId,
    splitRules: (route?.trafficSplit?.rules ?? []).map((rule) => ({
      conditions: toConditionRows(rule.conditions),
      targets: rule.targets.map((target) => ({
        clusterId: target.clusterId,
        weight: target.weight,
      })),
    })),
    bindingMode: binding?.consumerGroupId ? "group" : binding?.consumerIds.length ? "consumer" : "",
    consumerIds: binding?.consumerIds ?? [],
    consumerGroupId: binding?.consumerGroupId ?? "",
    serverAddr: route?.serverAddr ?? "",
    serverPort: route?.serverPort ?? 0,
    remoteAddr: route?.remoteAddr ?? "",
    sniMode: route?.snis.length ? "snis" : route?.sni ? "sni" : "none",
    sni: route?.sni ?? "",
    snis: route?.snis.join(", ") ?? "",
    tlsPassthrough: route?.tlsPassthrough ?? false,
    plugins: (route?.plugins as PluginValues | undefined) ?? {},
  };
}

export function splitList(text: string): string[] {
  return text
    .split(/[\s,]+/)
    .map((item) => item.trim())
    .filter(Boolean);
}

export function conditionRowIncomplete(row: ConditionRow): boolean {
  return row.subject.trim().length === 0 || splitList(row.values).length === 0;
}

export function conditionRowsToPayload(rows: ConditionRow[]): RouteCondition[] {
  return rows
    .map((row) => ({
      subject: row.subject.trim(),
      operator: row.operator,
      values: splitList(row.values),
    }))
    .filter((row) => row.subject.length > 0 && row.values.length > 0);
}

/** Declared methods that still lack a scope mapping (HEAD is covered by GET). */
export function unmappedScopeMethods(state: RouteFormState): string[] {
  if (state.protection !== "bearer" || state.kind !== "http") {
    return [];
  }

  const hasScopes = Object.values(state.methodScopes).some((scopes) => scopes.length > 0);
  if (!hasScopes) {
    return [];
  }

  return state.methods.filter((method) => {
    if (method === "OPTIONS") {
      return false;
    }

    if ((state.methodScopes[method] ?? []).length > 0) {
      return false;
    }

    return !(method === "HEAD" && (state.methodScopes.GET ?? []).length > 0);
  });
}

export function buildRoutePayload(state: RouteFormState): RoutePayload {
  const stream = state.kind === "stream";
  const scopes = Object.fromEntries(
    Object.entries(state.methodScopes).filter(
      ([method, values]) => values.length > 0 && state.methods.includes(method),
    ),
  );

  return {
    kind: state.kind,
    applicationId: state.applicationId,
    name: state.name.trim(),
    description: state.description.trim() || null,
    hosts: stream ? [] : splitList(state.hosts),
    paths: stream ? [] : state.paths.filter((path) => path.value.trim()),
    vars: stream ? [] : conditionRowsToPayload(state.vars),
    remoteAddrs: stream ? [] : splitList(state.remoteAddrs),
    methods: stream ? [] : state.methods,
    methodScopes: !stream && state.protection === "bearer" && Object.keys(scopes).length > 0
      ? scopes
      : null,
    priority: state.priority,
    enableWebsocket: stream ? false : state.enableWebsocket,
    protection: stream ? "anonymous" : state.protection,
    upstreamClusterId: state.upstreamClusterId,
    trafficSplit:
      !stream && state.splitRules.length > 0
        ? {
            rules: state.splitRules.map((rule) => ({
              conditions: conditionRowsToPayload(rule.conditions),
              targets: rule.targets.map((target) => ({
                clusterId: target.clusterId,
                weight: target.weight,
              })),
            })),
          }
        : null,
    consumerBinding:
      !stream && state.protection === "api_key" && state.bindingMode
        ? {
            mode: state.bindingMode,
            consumerIds: state.bindingMode === "consumer" ? state.consumerIds : null,
            consumerGroupId: state.bindingMode === "group" ? state.consumerGroupId : null,
          }
        : null,
    serverAddr: stream ? state.serverAddr.trim() || null : null,
    serverPort: stream ? state.serverPort : null,
    remoteAddr: stream ? state.remoteAddr.trim() || null : null,
    sni: stream && state.sniMode === "sni" ? state.sni.trim().toLowerCase() || null : null,
    snis: stream && state.sniMode === "snis" ? splitList(state.snis).map((sni) => sni.toLowerCase()) : [],
    tlsPassthrough: stream ? state.tlsPassthrough : false,
    plugins: toPluginPayload(state.plugins),
    enabled: state.enabled,
  };
}
