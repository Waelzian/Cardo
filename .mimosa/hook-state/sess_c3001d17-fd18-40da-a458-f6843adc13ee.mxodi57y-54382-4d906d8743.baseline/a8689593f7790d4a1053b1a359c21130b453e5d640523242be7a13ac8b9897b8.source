/** 插件目录文案的类型与类别顺序；文案只在前端维护，后端不再承担展示文案。 */
export type PluginCategory =
  | "access"
  | "traffic"
  | "transform"
  | "observe"
  | "ai"
  | "other";

export const PLUGIN_CATEGORY_ORDER: PluginCategory[] = [
  "access",
  "traffic",
  "transform",
  "observe",
  "ai",
  "other",
];

export type PluginCopyEntry = {
  name: string;
  category: PluginCategory;
  zh: { title: string; summary: string };
  en: { title: string; summary: string };
  /** 搜索别名词，例如“限流”“qps”；两种语言共用。 */
  keywords?: string[];
};

/** 字段术语：label 必填，hint 可选；没有译名的字段回退到原始技术名。 */
export type FieldCopyEntry = {
  zh: string;
  en: string;
  hintZh?: string;
  hintEn?: string;
};
