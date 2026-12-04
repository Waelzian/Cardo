import type { PluginCopyEntry } from "./types";

/** 访问与安全：地址、客户端、请求校验、跨域与 WAF。 */
export const accessPlugins: PluginCopyEntry[] = [
  {
    name: "ip-restriction",
    category: "access",
    keywords: ["白名单", "黑名单", "ip", "allowlist"],
    zh: {
      title: "IP 访问控制",
      summary: "按来源地址白名单或黑名单放行。",
    },
    en: {
      title: "IP access control",
      summary: "Allow or deny requests by client address lists.",
    },
  },
  {
    name: "ua-restriction",
    category: "access",
    zh: {
      title: "User-Agent 访问控制",
      summary: "按 User-Agent 白名单或黑名单放行。",
    },
    en: {
      title: "User-Agent access control",
      summary: "Allow or deny requests by User-Agent lists.",
    },
  },
  {
    name: "referer-restriction",
    category: "access",
    zh: {
      title: "Referer 访问控制",
      summary: "按 Referer 白名单或黑名单放行。",
    },
    en: {
      title: "Referer access control",
      summary: "Allow or deny requests by Referer lists.",
    },
  },
  {
    name: "csrf",
    category: "access",
    zh: {
      title: "CSRF 防护",
      summary: "校验 CSRF 令牌；密钥按敏感字段保存。",
    },
    en: {
      title: "CSRF protection",
      summary: "Validate CSRF tokens; the key is stored as a secret.",
    },
  },
  {
    name: "uri-blocker",
    category: "access",
    zh: {
      title: "URI 拦截",
      summary: "按正则拦截请求路径。",
    },
    en: {
      title: "URI blocker",
      summary: "Block request paths by regular expression.",
    },
  },
  {
    name: "request-validation",
    category: "access",
    zh: {
      title: "请求校验",
      summary: "按 JSON Schema 校验请求头与请求体。",
    },
    en: {
      title: "Request validation",
      summary: "Validate headers and body against JSON schemas.",
    },
  },
  {
    name: "real-ip",
    category: "access",
    zh: {
      title: "真实 IP",
      summary: "从可信代理头还原客户端真实地址。",
    },
    en: {
      title: "Real IP",
      summary: "Recover the client address from trusted proxy headers.",
    },
  },
  {
    name: "data-mask",
    category: "access",
    zh: {
      title: "数据脱敏",
      summary: "对响应中的敏感字段做脱敏。",
    },
    en: {
      title: "Data masking",
      summary: "Mask sensitive fields in responses.",
    },
  },
  {
    name: "acl",
    category: "access",
    zh: {
      title: "访问控制列表",
      summary: "按调用方或地址分组做黑白名单。",
    },
    en: {
      title: "Access control list",
      summary: "Allow or deny by consumer or address groups.",
    },
  },
  {
    name: "attach-consumer-label",
    category: "access",
    zh: {
      title: "附加调用方标签",
      summary: "把调用方标签写入请求头，供上游识别。",
    },
    en: {
      title: "Attach consumer labels",
      summary: "Write consumer labels into request headers for the upstream.",
    },
  },
  {
    name: "chaitin-waf",
    category: "access",
    zh: {
      title: "长亭 WAF",
      summary: "对接长亭雷池检测并拦截请求。",
    },
    en: {
      title: "Chaitin WAF",
      summary: "Detect and block requests through Chaitin SafeLine.",
    },
  },
  {
    name: "oas-validator",
    category: "access",
    zh: {
      title: "OpenAPI 校验",
      summary: "按 OpenAPI 文档校验请求参数与请求体。",
    },
    en: {
      title: "OpenAPI validation",
      summary: "Validate request parameters and bodies against an OpenAPI document.",
    },
  },
  {
    name: "cors",
    category: "access",
    keywords: ["跨域", "preflight", "origin"],
    zh: {
      title: "跨域",
      summary: "为路由添加 CORS 响应头，启用时自动处理预检。",
    },
    en: {
      title: "CORS",
      summary: "Add CORS headers and answer preflight requests automatically.",
    },
  },
];
