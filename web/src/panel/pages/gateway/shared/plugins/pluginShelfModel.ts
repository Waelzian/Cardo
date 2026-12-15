import type { MessageKey } from "@/shared/i18n/messages";
import type { PluginCategory } from "./copy/types";
import type { PluginItem } from "./pluginItem";

export const CATEGORY_KEYS: Record<PluginCategory, MessageKey> = {
  access: "gateway.plugins.category.access",
  traffic: "gateway.plugins.category.traffic",
  transform: "gateway.plugins.category.transform",
  observe: "gateway.plugins.category.observe",
  ai: "gateway.plugins.category.ai",
  other: "gateway.plugins.category.other",
};

export type DrawerKey = PluginCategory | "blocked" | "common";
export type ShelfScope = "common" | "all";

/** 常用插件：默认视线只放这些，其余切到「全部」或搜索。 */
export const COMMON_PLUGINS = new Set([
  "limit-count",
  "limit-req",
  "limit-conn",
  "api-breaker",
  "cors",
  "ip-restriction",
  "request-validation",
  "proxy-rewrite",
  "response-rewrite",
  "proxy-cache",
  "gzip",
  "request-id",
]);

/** 按当前语言的可读名称排序，避免“内置在前、长尾在后”的隐式顺序。 */
export function sortByTitle(items: PluginItem[], lang: "zh" | "en"): PluginItem[] {
  return [...items].sort((left, right) =>
    left.title.localeCompare(right.title, lang === "zh" ? "zh-Hans" : "en"));
}
