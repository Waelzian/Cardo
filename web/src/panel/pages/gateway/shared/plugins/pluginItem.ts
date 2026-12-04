import type { PluginCategory } from "./copy/types";

export type PluginItem = {
  name: string;
  kind: "typed" | "schema";
  title: string;
  summary: string;
  category: PluginCategory;
  /** 已在该接入规则/分组/全局中启用。 */
  enabled: boolean;
  /** 当前上下文不允许启用（缺 API Key、上游协议不符等）。 */
  blocked: boolean;
  /** 需要用户处理的原因：不可用、按调用方限流不合法等。 */
  note: string | null;
  /** 搜索别名词，例如“限流”“qps”。 */
  keywords: string[];
  /** 插件有 metadata schema，但面板暂不管理。 */
  hasMetadata: boolean;
};
