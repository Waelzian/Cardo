import type { PluginCopyEntry } from "./types";

/** AI 网关：模型代理、提示词处理、缓存与内容审核。 */
export const aiPlugins: PluginCopyEntry[] = [
  {
    name: "ai-proxy",
    category: "ai",
    zh: {
      title: "AI 代理",
      summary: "把 OpenAI 兼容请求转发到模型服务。",
    },
    en: {
      title: "AI proxy",
      summary: "Proxy OpenAI-compatible requests to a model provider.",
    },
  },
  {
    name: "ai-proxy-multi",
    category: "ai",
    zh: {
      title: "多模型 AI 代理",
      summary: "在多个模型实例间分流与故障转移。",
    },
    en: {
      title: "Multi-model AI proxy",
      summary: "Balance and fail over across model instances.",
    },
  },
  {
    name: "ai-cache",
    category: "ai",
    zh: {
      title: "AI 响应缓存",
      summary: "缓存模型响应以减少重复调用。",
    },
    en: {
      title: "AI response cache",
      summary: "Cache model responses to avoid repeated calls.",
    },
  },
  {
    name: "ai-rag",
    category: "ai",
    zh: {
      title: "RAG 检索增强",
      summary: "从向量库检索上下文后再交给模型。",
    },
    en: {
      title: "RAG retrieval",
      summary: "Retrieve context from a vector store before calling the model.",
    },
  },
  {
    name: "ai-rate-limiting",
    category: "ai",
    zh: {
      title: "AI 用量限流",
      summary: "按请求数或 token 用量限流。",
    },
    en: {
      title: "AI usage limit",
      summary: "Limit requests or token usage.",
    },
  },
  {
    name: "ai-prompt-guard",
    category: "ai",
    zh: {
      title: "提示词防护",
      summary: "拦截命中规则的提示词。",
    },
    en: {
      title: "Prompt guard",
      summary: "Block prompts that match deny patterns.",
    },
  },
  {
    name: "ai-prompt-decorator",
    category: "ai",
    zh: {
      title: "提示词装饰",
      summary: "在请求前后追加提示词。",
    },
    en: {
      title: "Prompt decorator",
      summary: "Prepend or append prompts.",
    },
  },
  {
    name: "ai-prompt-template",
    category: "ai",
    zh: {
      title: "提示词模板",
      summary: "用模板把请求转换为提示词。",
    },
    en: {
      title: "Prompt template",
      summary: "Turn requests into prompts with templates.",
    },
  },
  {
    name: "ai-request-rewrite",
    category: "ai",
    zh: {
      title: "AI 请求改写",
      summary: "用模型改写请求后再转发。",
    },
    en: {
      title: "AI request rewrite",
      summary: "Rewrite requests with a model before proxying.",
    },
  },
  {
    name: "ai-aws-content-moderation",
    category: "ai",
    zh: {
      title: "AWS 内容审核",
      summary: "调用 AWS 审核请求与响应内容。",
    },
    en: {
      title: "AWS content moderation",
      summary: "Moderate request and response content with AWS.",
    },
  },
  {
    name: "ai-aliyun-content-moderation",
    category: "ai",
    zh: {
      title: "阿里云内容审核",
      summary: "调用阿里云审核请求与响应内容。",
    },
    en: {
      title: "Alibaba Cloud moderation",
      summary: "Moderate request and response content with Alibaba Cloud.",
    },
  },
  {
    name: "ai-lakera-guard",
    category: "ai",
    zh: {
      title: "Lakera 提示防护",
      summary: "调用 Lakera 检测提示词风险。",
    },
    en: {
      title: "Lakera guard",
      summary: "Screen prompts for risk with Lakera Guard.",
    },
  },
];
