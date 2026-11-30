import { useI18n } from "@/i18n/I18nProvider";
import "./TopBar.css";

export function LanguageToggle() {
  const { t, lang, setLang } = useI18n();

  return (
    <div className="shell-language" role="group" aria-label={t("top.language")}>
      <button type="button" lang="zh-CN" aria-label="中文" aria-pressed={lang === "zh"} onClick={() => setLang("zh")}>
        中
      </button>
      <button type="button" lang="en" aria-label="English" aria-pressed={lang === "en"} onClick={() => setLang("en")}>
        EN
      </button>
    </div>
  );
}
