import type { PluginCopyEntry } from "./types";

/** 流量治理：限流、熔断、缓存、缓冲与条件编排。 */
export const trafficPlugins: PluginCopyEntry[] = [
  {
    name: "limit-req",
    category: "traffic",
    keywords: ["限流", "限速", "qps", "rate"],
    zh: {
      title: "请求速率限制",
      summary: "按变量做漏桶限速，超出即拒绝。",
    },
    en: {
      title: "Request rate limit",
      summary: "Leaky-bucket rate limit per key; requests over the rate are rejected.",
    },
  },
  {
    name: "limit-conn",
    category: "traffic",
    keywords: ["限流", "并发", "concurrency"],
    zh: {
      title: "并发连接限制",
      summary: "限制单键的并发连接数。",
    },
    en: {
      title: "Concurrent connection limit",
      summary: "Cap concurrent connections per key.",
    },
  },
  {
    name: "limit-count",
    category: "traffic",
    keywords: ["限流", "计数", "quota"],
    zh: {
      title: "请求计数限制",
      summary: "在固定时间窗口内限制请求数。",
    },
    en: {
      title: "Request count limit",
      summary: "Cap requests within a fixed time window.",
    },
  },
  {
    name: "api-breaker",
    category: "traffic",
    keywords: ["熔断", "circuit"],
    zh: {
      title: "熔断",
      summary: "按上游错误率自动熔断，恢复后放行。",
    },
    en: {
      title: "Circuit breaker",
      summary: "Trip on upstream error rates and recover automatically.",
    },
  },
  {
    name: "proxy-cache",
    category: "traffic",
    keywords: ["缓存", "cache"],
    zh: {
      title: "响应缓存",
      summary: "按方法、状态码与缓存键缓存上游响应。",
    },
    en: {
      title: "Response cache",
      summary: "Cache upstream responses by method, status, and key.",
    },
  },
  {
    name: "fault-injection",
    category: "traffic",
    zh: {
      title: "故障注入",
      summary: "注入延迟或错误响应，用于演练与验证。",
    },
    en: {
      title: "Fault injection",
      summary: "Inject delays or error responses for drills and verification.",
    },
  },
  {
    name: "client-control",
    category: "traffic",
    zh: {
      title: "客户端控制",
      summary: "限制请求体大小与读取超时。",
    },
    en: {
      title: "Client control",
      summary: "Limit request body size and read timeouts.",
    },
  },
  {
    name: "graphql-limit-count",
    category: "traffic",
    zh: {
      title: "GraphQL 查询限流",
      summary: "限制单次请求中的 GraphQL 查询数量。",
    },
    en: {
      title: "GraphQL query limit",
      summary: "Limit the number of GraphQL queries per request.",
    },
  },
  {
    name: "graphql-proxy-cache",
    category: "traffic",
    zh: {
      title: "GraphQL 响应缓存",
      summary: "按 GraphQL 查询缓存上游响应。",
    },
    en: {
      title: "GraphQL response cache",
      summary: "Cache upstream responses per GraphQL query.",
    },
  },
  {
    name: "proxy-buffering",
    category: "traffic",
    zh: {
      title: "上游响应缓冲",
      summary: "控制是否缓冲上游响应体。",
    },
    en: {
      title: "Upstream buffering",
      summary: "Control buffering of upstream response bodies.",
    },
  },
  {
    name: "proxy-control",
    category: "traffic",
    zh: {
      title: "代理行为控制",
      summary: "调整请求缓冲、超时等代理行为。",
    },
    en: {
      title: "Proxy control",
      summary: "Tune request buffering and proxy timeouts.",
    },
  },
  {
    name: "traffic-label",
    category: "traffic",
    zh: {
      title: "流量标签",
      summary: "给请求打标签，便于指标与日志区分。",
    },
    en: {
      title: "Traffic labels",
      summary: "Tag requests so metrics and logs can tell them apart.",
    },
  },
  {
    name: "workflow",
    category: "traffic",
    zh: {
      title: "工作流",
      summary: "按条件串接多个插件的动作。",
    },
    en: {
      title: "Workflow",
      summary: "Chain plugin actions behind conditions.",
    },
  },
];
