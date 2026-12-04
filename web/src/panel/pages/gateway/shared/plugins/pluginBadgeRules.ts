export type PluginBadgeKey =
  | "routeOnly"
  | "apiKey"
  | "rewritesErrors"
  | "kafkaUpstream"
  | "wsUpstream"
  | "external"
  | "avoidProduction";

const BADGES: Record<string, PluginBadgeKey[]> = {
  cors: ["routeOnly"],
  acl: ["apiKey"],
  "attach-consumer-label": ["apiKey"],
  "response-rewrite": ["rewritesErrors"],
  "kafka-proxy": ["kafkaUpstream", "external"],
  "websocket-proxy": ["wsUpstream"],
  "fault-injection": ["avoidProduction"],
  mocking: ["avoidProduction"],
  echo: ["avoidProduction"],
  "chaitin-waf": ["external"],
  "oas-validator": ["external"],
  zipkin: ["external"],
  datadog: ["external"],
  "http-dubbo": ["external"],
  "skywalking-logger": ["external"],
};

const EXTERNAL_LOGGERS = new Set([
  "http-logger",
  "tcp-logger",
  "udp-logger",
  "kafka-logger",
  "rocketmq-logger",
  "syslog",
  "file-logger",
  "loki-logger",
  "elasticsearch-logger",
  "clickhouse-logger",
  "splunk-hec-logging",
  "google-cloud-logging",
  "sls-logger",
  "tencent-cloud-cls",
  "loggly",
  "lago",
]);

/** 工作面里的边界徽标：只标注会影响选型或排障的插件。 */
export function pluginBadges(name: string): PluginBadgeKey[] {
  if (BADGES[name]) {
    return BADGES[name];
  }

  if (name.startsWith("ai-")) {
    return ["external"];
  }

  if (EXTERNAL_LOGGERS.has(name)) {
    return ["external"];
  }

  return [];
}
