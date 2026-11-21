import { Link } from "react-router-dom";
import { BrandLogo } from "@/components/brand/BrandLogo";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission, homePathFor } from "@/lib/permissions";
import type { ReactNode } from "react";
import "./PortalShell.css";

type Props = {
  title: string;
  subtitle?: string;
  children: ReactNode;
  footer?: ReactNode;
  wide?: boolean;
  bare?: boolean;
};

export function PortalShell({ title, subtitle, children, footer, wide, bare }: Props) {
  const { t, lang, setLang } = useI18n();
  const { user } = useSession();
  const showBack = user && hasPermission(user, "platform.read");
  const brandTarget = user ? homePathFor(user) : "/login";

  return (
    <div className="portal">
      <header className="portal-top">
        <Link to={brandTarget} className="portal-brand">
          <BrandLogo lang={lang} height={24} />
        </Link>
        <div className="portal-top-actions">
          {showBack ? (
            <Link to="/overview" className="link-button">
              {t("nav.backToPanel")}
            </Link>
          ) : null}
          <div className="top-lang" role="group" aria-label={t("top.language")}>
            <button type="button" aria-pressed={lang === "zh"} onClick={() => setLang("zh")}>
              中
            </button>
            <button type="button" aria-pressed={lang === "en"} onClick={() => setLang("en")}>
              EN
            </button>
          </div>
        </div>
      </header>

      <main className={`portal-main${wide ? " portal-main--wide" : ""}`}>
        {bare ? (
          children
        ) : (
          <section className="portal-card" aria-labelledby="portal-title">
            <header className="portal-head">
              <h1 id="portal-title">{title}</h1>
              {subtitle ? <p>{subtitle}</p> : null}
            </header>
            <div className="portal-body">{children}</div>
            {footer ? <footer className="portal-foot">{footer}</footer> : null}
          </section>
        )}
      </main>

      <footer className="portal-legal">
        <span>Cardo（枢）</span>
        <span>{t("app.tagline")}</span>
      </footer>
    </div>
  );
}
