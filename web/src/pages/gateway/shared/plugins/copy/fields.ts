import { accessFields } from "./fields/access";
import { limitFields } from "./fields/limits";
import { observeFields } from "./fields/observe";
import { transformFields } from "./fields/transform";
import { transportFields } from "./fields/transport";
import type { FieldCopyEntry } from "./types";

/** 字段术语表：按字段名解析，插件级差异放在 overrides 里。 */
export const pluginFieldCopy: Record<string, FieldCopyEntry> = {
  ...transportFields,
  ...limitFields,
  ...accessFields,
  ...transformFields,
  ...observeFields,
};

const secretKey: FieldCopyEntry = {
  zh: "密钥",
  en: "Secret key",
  hintZh: "用于签名校验的密钥，保存后不再回显。",
  hintEn: "Signing key; it is not shown again after saving.",
};

const limitKey: FieldCopyEntry = {
  zh: "限流键",
  en: "Limit key",
  hintZh: "按哪个变量计数，例如 remote_addr。",
  hintEn: "Which variable to count by, e.g. remote_addr.",
};

export const pluginFieldOverrides: Record<string, Record<string, FieldCopyEntry>> = {
  csrf: { key: secretKey },
  "limit-req": { key: limitKey },
  "limit-conn": { key: limitKey },
  "limit-count": { key: limitKey },
  "request-id": {
    header_name: { zh: "请求头名", en: "Header name" },
    include_in_response: {
      zh: "写入响应头",
      en: "Echo in response",
      hintZh: "把生成的 ID 放进响应头，便于客户端排障。",
      hintEn: "Return the generated ID in the response header.",
    },
    algorithm: { zh: "生成算法", en: "ID algorithm" },
    range_id: { zh: "ID 范围", en: "ID range" },
    char_set: { zh: "字符集", en: "Character set" },
  },
  redirect: {
    uri: { zh: "目标路径", en: "Target URI" },
  },
  "proxy-rewrite": {
    uri: { zh: "上游路径", en: "Upstream URI" },
    host: { zh: "上游 Host", en: "Upstream Host" },
    method: { zh: "请求方法", en: "Request method" },
    headers: { zh: "请求头改写", en: "Header overrides" },
    use_real_request_uri_unsafe: {
      zh: "使用原始请求路径",
      en: "Use raw request URI",
    },
  },
  mocking: {
    status_code: { zh: "Mock 状态码", en: "Mock status" },
  },
  "proxy-mirror": {
    host: { zh: "镜像上游地址", en: "Mirror upstream" },
    path: { zh: "镜像路径", en: "Mirror path" },
  },
};
