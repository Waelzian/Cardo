import { ChevronRight, Search } from "lucide-react";
import { useEffect } from "react";
import { useLocation } from "react-router-dom";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import "./TopBar.css";

const titles: Record<string, { section: MessageKey; page: MessageKey }> = {
  "/overview": { section: "nav.primary", page: "nav.overview" },
  "/identity/users": { section: "nav.identity", page: "nav.users" },
  "/identity/groups": { section: "nav.identity", page: "nav.groups" },
  "/identity/roles": { section: "nav.identity", page: "nav.roles" },
  "/identity/clients": { section: "nav.identity", page: "nav.clients" },
  "/identity/resources": { section: "nav.identity", page: "nav.resources" },
  "/identity/scopes": { section: "nav.identity", page: "nav.scopes" },
  "/identity/signing-keys": { section: "nav.identity", page: "nav.keys" },
  "/identity/settings": { section: "nav.identity", page: "nav.settings" },
};

function focusPageSearch() {
  document.getElementById("page-search")?.focus();
}

export function TopBar() {
  const { lang, setLang, t } = useI18n();
  const { pathname } = useLocation();
  const crumb = titles[pathname] ?? { section: "nav.primary", page: "nav.overview" };

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
        const target = document.getElementById("page-search");
        if (target) {
          event.preventDefault();
          target.focus();
        }
      }
    }

    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  return (
    <header className="top">
      <nav className="top-crumb" aria-label={t("nav.primary")}>
        <span>{t(crumb.section)}</span>
        <ChevronRight size={12} strokeWidth={1.5} aria-hidden="true" />
        <b aria-current="page">{t(crumb.page)}</b>
      </nav>

      <button type="button" className="top-search" onClick={focusPageSearch}>
        <Search size={14} strokeWidth={1.5} aria-hidden="true" />
        <span>{t("top.search")}</span>
        <kbd>⌘K</kbd>
      </button>

      <span className="top-demo">{t("top.demo")}</span>

      <div className="top-lang" role="group" aria-label={t("top.language")}>
        <button type="button" aria-pressed={lang === "zh"} onClick={() => setLang("zh")}>
          中
        </button>
        <button type="button" aria-pressed={lang === "en"} onClick={() => setLang("en")}>
          EN
        </button>
      </div>

      <div className="top-account" aria-label={t("top.account")}>
        <span className="top-avatar" aria-hidden="true">
          M1
        </span>
        <span>M1 Admin</span>
      </div>
    </header>
  );
}
