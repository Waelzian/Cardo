import type { FieldCopyEntry } from "../types";

/** 连接与传输类字段。 */
export const transportFields: Record<string, FieldCopyEntry> = {
  timeout: {
    zh: "超时（秒）",
    en: "Timeout (s)",
    hintZh: "请求上游的超时时间。",
    hintEn: "Upstream request timeout in seconds.",
  },
  connect_timeout: {
    zh: "连接超时（秒）",
    en: "Connect timeout (s)",
  },
  read_timeout: {
    zh: "读取超时（秒）",
    en: "Read timeout (s)",
  },
  send_timeout: {
    zh: "发送超时（秒）",
    en: "Send timeout (s)",
  },
  ssl_verify: {
    zh: "校验上游证书",
    en: "Verify upstream certificate",
    hintZh: "开启后需要同时提供 CA 证书，否则校验会失败。",
    hintEn: "Requires a CA certificate; otherwise verification fails.",
  },
  tls: { zh: "启用 TLS", en: "Enable TLS" },
  use_tls: { zh: "使用 TLS", en: "Use TLS" },
  keepalive: {
    zh: "长连接",
    en: "Keepalive",
    hintZh: "复用与上游的连接，减少握手开销。",
    hintEn: "Reuse upstream connections to avoid repeated handshakes.",
  },
  keepalive_timeout: {
    zh: "长连接超时（毫秒）",
    en: "Keepalive timeout (ms)",
    hintZh: "空闲连接保留多久，默认 60000。",
    hintEn: "How long idle connections stay open; default 60000.",
  },
  keepalive_pool: {
    zh: "长连接池大小",
    en: "Keepalive pool size",
    hintZh: "每个上游保留的连接数，默认 30。",
    hintEn: "Connections kept per upstream; default 30.",
  },
  max_retry_count: {
    zh: "最大重试次数",
    en: "Max retries",
    hintZh: "失败后重试上游的次数。",
    hintEn: "Upstream retries after a failure.",
  },
  max_retries: {
    zh: "最大重试次数",
    en: "Max retries",
  },
  retry_delay: {
    zh: "重试间隔（秒）",
    en: "Retry delay (s)",
    hintZh: "两次重试之间的等待时间。",
    hintEn: "Time to wait between retries.",
  },
  buffer_duration: {
    zh: "缓冲时长（秒）",
    en: "Buffer duration (s)",
    hintZh: "日志批量发送的最长等待时间。",
    hintEn: "Longest wait before a log batch is flushed.",
  },
  inactive_timeout: {
    zh: "空闲刷新（秒）",
    en: "Idle flush (s)",
    hintZh: "缓冲多久没有新数据就发送。",
    hintEn: "Flush the buffer after this idle period.",
  },
  batch_max_size: {
    zh: "批量条数",
    en: "Batch size",
    hintZh: "单批最多发送多少条。",
    hintEn: "Maximum entries per batch.",
  },
  max_req_body_size: {
    zh: "请求体上限（字节）",
    en: "Max request body (bytes)",
    hintZh: "超过上限的请求会被拒绝或截断。",
    hintEn: "Requests over this size are rejected or truncated.",
  },
  max_resp_body_size: {
    zh: "响应体上限（字节）",
    en: "Max response body (bytes)",
  },
  max_body_size: {
    zh: "请求体上限（字节）",
    en: "Max body size (bytes)",
  },
  max_response_bytes: {
    zh: "响应上限（字节）",
    en: "Max response (bytes)",
  },
  max_req_body_bytes: {
    zh: "请求体记录上限（字节）",
    en: "Logged request body cap (bytes)",
    hintZh: "日志中最多记录多少请求体字节。",
    hintEn: "Maximum request body bytes kept in the log.",
  },
  max_resp_body_bytes: {
    zh: "响应体记录上限（字节）",
    en: "Logged response body cap (bytes)",
  },
  host: { zh: "主机", en: "Host" },
  port: { zh: "端口", en: "Port" },
  path: { zh: "路径", en: "Path" },
  scheme: { zh: "协议", en: "Scheme" },
  sock_type: { zh: "Socket 类型", en: "Socket type" },
  pool_size: { zh: "连接池大小", en: "Pool size" },
  endpoint: { zh: "服务地址", en: "Endpoint" },
  endpoint_addr: { zh: "服务地址", en: "Endpoint address" },
  endpoint_addrs: { zh: "服务地址列表", en: "Endpoint addresses" },
  endpoint_uri: { zh: "服务地址", en: "Endpoint URI" },
  service_name: { zh: "服务名", en: "Service name" },
  service_version: { zh: "服务版本", en: "Service version" },
  service_instance_name: { zh: "服务实例名", en: "Service instance" },
  brokers: { zh: "Broker 地址列表", en: "Broker list" },
  broker_list: { zh: "Broker 地址列表", en: "Broker list" },
  nameserver_list: { zh: "名称服务地址", en: "Name server list" },
  cluster_name: { zh: "集群名", en: "Cluster name" },
  server_addr: { zh: "服务地址", en: "Server address" },
  client_max_payload_len: {
    zh: "客户端载荷上限（字节）",
    en: "Client payload cap (bytes)",
  },
  upstream_max_payload_len: {
    zh: "上游载荷上限（字节）",
    en: "Upstream payload cap (bytes)",
  },
  streaming_flush_interval_ms: {
    zh: "流式刷新间隔（毫秒）",
    en: "Streaming flush interval (ms)",
  },
  max_stream_duration_ms: {
    zh: "最长流式时长（毫秒）",
    en: "Max stream duration (ms)",
  },
  request_buffering: {
    zh: "请求缓冲",
    en: "Request buffering",
    hintZh: "先完整收下请求体再转发；关闭可降低大请求延迟。",
    hintEn: "Buffer the whole request body before proxying; disable to lower latency.",
  },
  disable_proxy_buffering: {
    zh: "关闭代理缓冲",
    en: "Disable proxy buffering",
  },
  forward_compressed: {
    zh: "转发压缩内容",
    en: "Forward compressed",
  },
  tls_options: {
    zh: "TLS 选项",
    en: "TLS options",
  },
  access_key: {
    zh: "访问密钥",
    en: "Access key",
  },
  max_response_body_size: {
    zh: "响应体上限（字节）",
    en: "Max response body (bytes)",
  },
};
