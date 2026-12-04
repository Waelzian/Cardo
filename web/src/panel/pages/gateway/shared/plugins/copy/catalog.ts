import { accessPlugins } from "./access";
import { aiPlugins } from "./ai";
import { observePlugins } from "./observe";
import { trafficPlugins } from "./traffic";
import { transformPlugins } from "./transform";
import {
  PLUGIN_CATEGORY_ORDER,
  type PluginCategory,
  type PluginCopyEntry,
} from "./types";

const entries: PluginCopyEntry[] = [
  ...accessPlugins,
  ...trafficPlugins,
  ...transformPlugins,
  ...observePlugins,
  ...aiPlugins,
];

export const pluginCopy: Record<string, PluginCopyEntry> = Object.fromEntries(
  entries.map((entry) => [entry.name, entry]),
);

export function pluginCategoryIndex(): Record<PluginCategory, number> {
  return Object.fromEntries(
    PLUGIN_CATEGORY_ORDER.map((category, index) => [category, index]),
  ) as Record<PluginCategory, number>;
}

export { PLUGIN_CATEGORY_ORDER };
export type { PluginCategory, PluginCopyEntry };
