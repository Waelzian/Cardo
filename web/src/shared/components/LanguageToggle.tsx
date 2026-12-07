import { useRef } from "react";
import { useSlidingIndicator } from "@/shared/hooks/useSlidingIndicator";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./LanguageToggle.css";

export function LanguageToggle() {
  const { t, lang, setLang } = useI18n();
  const root = useRef<HTMLDivElement>(null);
  // 道岔：选中滑块在「中 / EN」之间滑动。
  const thumb = useSlidingIndicator(root, '[aria-pressed="true"]', [lang]);

  return (
    <div className="shell-language" role="group" aria-label={t("top.language")} ref={root}>
      <button type="button" lang="zh-CN" aria-label="中文" aria-pressed={lang === "zh"} onClick={() => setLang("zh")}>
        中
      </button>
      <button type="button" lang="en" aria-label="English" aria-pressed={lang === "en"} onClick={() => setLang("en")}>
        EN
      </button>
      {thumb ? <span className="shell-language__thumb" aria-hidden="true" style={thumb.box} /> : null}
    </div>
  );
}
