import { useMemo } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { pluginCopy } from "./copy/catalog";
import { pluginFieldCopy, pluginFieldOverrides } from "./copy/fields";
import type { PluginCategory } from "./copy/types";

export type PluginDescriptor = {
  name: string;
  /** 后端类型化目录提供的名称；只有中文界面在词典缺失时使用。 */
  displayName?: string | null;
  /** 后端提供的说明；同样只作为中文兜底。 */
  description?: string | null;
};

export type ResolvedFieldLabel = {
  label: string;
  /** 有译名时一并显示的技术名，便于对照 APISIX 文档。 */
  code: string | null;
};

export type ResolvedHint = {
  text: string;
  /** true 表示 APISIX schema 原厂说明，界面会用“上游”标记。 */
  upstream: boolean;
};

/**
 * 插件与字段文案的唯一解析入口：
 * 标题/说明来自前端词典；字段标签优先译名，说明优先插件自己的中文描述。
 */
export function usePluginCopy() {
  const { lang } = useI18n();

  return useMemo(() => {
    const title = (plugin: PluginDescriptor): string => {
      const entry = pluginCopy[plugin.name];

      if (entry) {
        return entry[lang].title;
      }

      if (lang === "zh" && plugin.displayName) {
        return plugin.displayName;
      }

      return plugin.name;
    };

    const summary = (plugin: PluginDescriptor): string => {
      const entry = pluginCopy[plugin.name];

      if (entry && entry[lang].summary) {
        return entry[lang].summary;
      }

      if (lang === "zh" && plugin.description) {
        return plugin.description;
      }

      return "";
    };

    const category = (name: string): PluginCategory =>
      pluginCopy[name]?.category ?? "other";

    const fieldLabel = (plugin: string, field: string): ResolvedFieldLabel => {
      const entry = pluginFieldOverrides[plugin]?.[field] ?? pluginFieldCopy[field];

      if (entry) {
        return { label: entry[lang], code: field };
      }

      return { label: field, code: null };
    };

    const fieldHint = (
      plugin: string,
      field: string,
      options?: { backend?: string | null; schema?: string | null },
    ): ResolvedHint | null => {
      const entry = pluginFieldOverrides[plugin]?.[field] ?? pluginFieldCopy[field];

      if (lang === "zh") {
        // 类型化插件的字段说明按插件定制，优先于通用术语。
        if (options?.backend) {
          return { text: options.backend, upstream: false };
        }

        if (entry?.hintZh) {
          return { text: entry.hintZh, upstream: false };
        }
      } else if (entry?.hintEn) {
        return { text: entry.hintEn, upstream: false };
      }

      if (options?.schema) {
        return { text: options.schema, upstream: true };
      }

      return null;
    };

    return { lang, title, summary, category, fieldLabel, fieldHint };
  }, [lang]);
}
