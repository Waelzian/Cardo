import type { FieldCopyEntry } from "../types";

/** 限流、熔断与配额类字段。 */
export const limitFields: Record<string, FieldCopyEntry> = {
  key: {
    zh: "键",
    en: "Key",
    hintZh: "用于计数的变量，例如 remote_addr 或 http_x_key。",
    hintEn: "Variable used for counting, such as remote_addr or http_x_key.",
  },
  key_type: {
    zh: "键类型",
    en: "Key type",
    hintZh: "var 表示单个变量，var_combination 表示多个变量组合。",
    hintEn: "var for one variable, var_combination for several.",
  },
  rate: {
    zh: "速率（次/秒）",
    en: "Rate (req/s)",
    hintZh: "每秒允许的请求数。",
    hintEn: "Requests allowed per second.",
  },
  burst: {
    zh: "突发量",
    en: "Burst",
    hintZh: "允许超出速率的额外请求数。",
    hintEn: "Extra requests allowed above the rate.",
  },
  conn: {
    zh: "并发连接数",
    en: "Concurrent connections",
  },
  default_conn_delay: {
    zh: "默认延迟（秒）",
    en: "Default delay (s)",
  },
  only_use_default_delay: {
    zh: "只用默认延迟",
    en: "Use default delay only",
  },
  nodelay: {
    zh: "立即拒绝",
    en: "Reject immediately",
    hintZh: "超出突发量时立即拒绝，不排队等待。",
    hintEn: "Reject immediately once the burst allowance is used.",
  },
  count: {
    zh: "次数",
    en: "Count",
    hintZh: "时间窗口内允许的请求数。",
    hintEn: "Requests allowed per time window.",
  },
  time_window: {
    zh: "时间窗口（秒）",
    en: "Time window (s)",
  },
  window_type: {
    zh: "窗口类型",
    en: "Window type",
    hintZh: "fixed 为固定窗口，sliding 为滑动窗口。",
    hintEn: "fixed for fixed windows, sliding for sliding windows.",
  },
  policy: {
    zh: "存储策略",
    en: "Storage policy",
    hintZh: "local 在单机计数；redis 系列让多个网关实例共享计数。",
    hintEn: "local counts per node; redis variants share counts across gateway nodes.",
  },
  rejected_code: {
    zh: "拒绝状态码",
    en: "Rejection status",
    hintZh: "触发限制时返回的状态码，默认 503。",
    hintEn: "Status returned when the limit is hit; default 503.",
  },
  rejected_msg: {
    zh: "拒绝提示",
    en: "Rejection message",
  },
  deny_code: {
    zh: "拒绝状态码",
    en: "Deny status",
  },
  show_limit_quota_header: {
    zh: "返回配额响应头",
    en: "Return quota headers",
    hintZh: "在响应头中返回剩余配额。",
    hintEn: "Return the remaining quota in response headers.",
  },
  group: {
    zh: "分组",
    en: "Group",
  },
  rules: {
    zh: "规则",
    en: "Rules",
    hintZh: "多条规则组成的数组，按顺序匹配。",
    hintEn: "An array of rules evaluated in order.",
  },
  allow_degradation: {
    zh: "降级放行",
    en: "Allow degradation",
    hintZh: "限流组件不可用时仍然放行请求。",
    hintEn: "Let requests through when the limiter is unavailable.",
  },
  fail_mode: {
    zh: "失败模式",
    en: "Fail mode",
    hintZh: "依赖服务不可用时的行为，例如 open 或 closed。",
    hintEn: "Behavior when the dependency is unavailable, e.g. open or closed.",
  },
  max_breaker_sec: {
    zh: "最长熔断（秒）",
    en: "Max breaker time (s)",
  },
  break_response_code: {
    zh: "熔断状态码",
    en: "Breaker status",
  },
  break_response_body: {
    zh: "熔断响应体",
    en: "Breaker body",
  },
  break_response_headers: {
    zh: "熔断响应头",
    en: "Breaker headers",
  },
  healthy: {
    zh: "健康判定",
    en: "Healthy threshold",
  },
  unhealthy: {
    zh: "不健康判定",
    en: "Unhealthy threshold",
  },
  status_code: {
    zh: "状态码",
    en: "Status code",
  },
  ret_code: {
    zh: "状态码",
    en: "Status code",
  },
  response_code: {
    zh: "响应状态码",
    en: "Response status",
  },
  sync_interval: {
    zh: "同步间隔（秒）",
    en: "Sync interval (s)",
  },
  limit_strategy: {
    zh: "限流策略",
    en: "Limit strategy",
  },
  limit: {
    zh: "配额上限",
    en: "Limit",
  },
  cost_expr: {
    zh: "费用表达式",
    en: "Cost expression",
  },
  cost_strategy: {
    zh: "费用策略",
    en: "Cost strategy",
  },
  max_cost: {
    zh: "最大费用",
    en: "Max cost",
  },
  score_factor: {
    zh: "评分系数",
    en: "Score factor",
  },
  consumer_isolation: {
    zh: "按调用方隔离",
    en: "Per-consumer isolation",
  },
  message: { zh: "提示信息", en: "Message" },
  delay: { zh: "延迟（秒）", en: "Delay (s)" },
  abort: { zh: "中断请求", en: "Abort request" },
};
