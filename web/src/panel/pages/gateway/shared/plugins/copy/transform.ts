import type { PluginCopyEntry } from "./types";

/** 改写与转换：路径、响应、编解码与协议转换。 */
export const transformPlugins: PluginCopyEntry[] = [
  {
    name: "proxy-rewrite",
    category: "transform",
    zh: {
      title: "上游改写",
      summary: "改写上游路径、Host 与请求头。",
    },
    en: {
      title: "Upstream rewrite",
      summary: "Rewrite upstream URI, Host, and request headers.",
    },
  },
  {
    name: "response-rewrite",
    category: "transform",
    zh: {
      title: "响应改写",
      summary: "改写响应状态码、响应头与响应体。",
    },
    en: {
      title: "Response rewrite",
      summary: "Rewrite response status, headers, and body.",
    },
  },
  {
    name: "redirect",
    category: "transform",
    zh: {
      title: "重定向",
      summary: "按路径或正则重定向到新地址。",
    },
    en: {
      title: "Redirect",
      summary: "Redirect by URI or regular expression.",
    },
  },
  {
    name: "mocking",
    category: "transform",
    zh: {
      title: "Mock 响应",
      summary: "直接返回固定响应，不请求上游。",
    },
    en: {
      title: "Mock response",
      summary: "Return a fixed response without calling the upstream.",
    },
  },
  {
    name: "gzip",
    category: "transform",
    zh: {
      title: "Gzip 压缩",
      summary: "按类型压缩响应体。",
    },
    en: {
      title: "Gzip compression",
      summary: "Compress response bodies by content type.",
    },
  },
  {
    name: "body-transformer",
    category: "transform",
    zh: {
      title: "请求/响应体转换",
      summary: "用模板转换 JSON 或表单格式的请求体与响应体。",
    },
    en: {
      title: "Body transformer",
      summary: "Transform JSON or form bodies with templates.",
    },
  },
  {
    name: "request-decompress",
    category: "transform",
    zh: {
      title: "请求解压",
      summary: "自动解压请求体后再转发。",
    },
    en: {
      title: "Request decompression",
      summary: "Decompress request bodies before proxying.",
    },
  },
  {
    name: "degraphql",
    category: "transform",
    zh: {
      title: "GraphQL 映射",
      summary: "把 REST 请求映射为 GraphQL 查询。",
    },
    en: {
      title: "GraphQL mapping",
      summary: "Map REST requests to GraphQL queries.",
    },
  },
  {
    name: "grpc-web",
    category: "transform",
    zh: {
      title: "gRPC-Web 代理",
      summary: "把 gRPC-Web 请求转换为 gRPC。",
    },
    en: {
      title: "gRPC-Web proxy",
      summary: "Translate gRPC-Web requests into gRPC.",
    },
  },
  {
    name: "http-dubbo",
    category: "transform",
    zh: {
      title: "Dubbo 代理",
      summary: "把 HTTP 请求转为 Dubbo 调用。",
    },
    en: {
      title: "Dubbo proxy",
      summary: "Translate HTTP requests into Dubbo calls.",
    },
  },
  {
    name: "kafka-proxy",
    category: "transform",
    zh: {
      title: "Kafka 代理",
      summary: "把 HTTP 请求写入 Kafka 主题。",
    },
    en: {
      title: "Kafka proxy",
      summary: "Write HTTP requests into Kafka topics.",
    },
  },
  {
    name: "openapi-to-mcp",
    category: "transform",
    zh: {
      title: "OpenAPI 转 MCP",
      summary: "把 OpenAPI 操作暴露为 MCP 工具。",
    },
    en: {
      title: "OpenAPI to MCP",
      summary: "Expose OpenAPI operations as MCP tools.",
    },
  },
  {
    name: "websocket-proxy",
    category: "transform",
    zh: {
      title: "WebSocket 代理",
      summary: "把 HTTP 升级请求代理到 WebSocket 上游。",
    },
    en: {
      title: "WebSocket proxy",
      summary: "Proxy HTTP upgrades to a WebSocket upstream.",
    },
  },
];
