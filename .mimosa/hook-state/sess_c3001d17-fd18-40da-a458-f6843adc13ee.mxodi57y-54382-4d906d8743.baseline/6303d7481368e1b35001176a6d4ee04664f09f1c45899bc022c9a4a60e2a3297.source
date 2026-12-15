import type { ResolvedHint } from "./usePluginCopy";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./PluginWorkbench.css";

/**
 * 字段说明：翻译后的说明直接显示；APISIX schema 原厂说明加“上游”标记，
 * 明确它是技术参考而不是界面文案。
 */
export function PluginHint({ hint }: { hint: ResolvedHint }) {
  const { t } = useI18n();

  if (!hint.upstream) {
    return <>{hint.text}</>;
  }

  return (
    <>
      <span className="f-plugin-source">{t("gateway.plugins.upstreamNote")}</span>
      <span lang="en">{hint.text}</span>
    </>
  );
}
