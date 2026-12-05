import { ArrowRight, Moon, Sun } from "lucide-react";
import { useId, type FormEventHandler, type ReactNode } from "react";
import { BrandLogo } from "@/shared/components/brand/BrandLogo";
import { LanguageToggle } from "@/shared/components/LanguageToggle";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { toggleTheme, useTheme } from "@/shared/theme/theme";
import "./FocusTask.css";

export function FocusPortalShell({ children, wide = false }: { children: ReactNode; wide?: boolean }) {
  const { lang, t } = useI18n();
  const theme = useTheme();

  return (
    <div className={`focus-portal focus-theme${wide ? " focus-portal--wide" : ""}`}>
      <header className="focus-portal-header">
        <BrandLogo lang={lang} height={26} />
        <div className="focus-portal-controls">
          <button
            type="button"
            className="focus-portal-theme"
            onClick={toggleTheme}
            aria-label={t(theme === "day" ? "nav.themeToNight" : "nav.themeToDay")}
            title={t(theme === "day" ? "nav.themeToNight" : "nav.themeToDay")}
          >
            {theme === "day"
              ? <Moon size={18} strokeWidth={1.75} aria-hidden="true" />
              : <Sun size={18} strokeWidth={1.75} aria-hidden="true" />}
          </button>
          <LanguageToggle />
        </div>
      </header>
      <main className="focus-portal-main">{children}</main>
    </div>
  );
}

export function FocusTask({ title, description, children, actions, onSubmit, inlineActions }: {
  title: string;
  description?: ReactNode;
  children?: ReactNode;
  actions?: ReactNode;
  onSubmit?: FormEventHandler<HTMLFormElement>;
  inlineActions?: boolean;
}) {
  const id = useId();
  const body = (
    <>
      {children && <div className="f-task-content">{children}</div>}
      {actions && <div className={`f-task-actions${inlineActions ? " f-task-actions--inline" : ""}`}>{actions}</div>}
    </>
  );

  return (
    <section className="f-task" aria-labelledby={id}>
      <header className="f-task-heading">
        <h1 id={id}>{title}</h1>
        {description && <p>{description}</p>}
      </header>
      {onSubmit ? <form className="f-task-form" onSubmit={onSubmit}>{body}</form> : body}
    </section>
  );
}

export function FocusSubmit({ children, disabled }: { children: ReactNode; disabled?: boolean }) {
  return (
    <Button type="submit" className="f-task-primary" disabled={disabled}>
      <span>{children}</span>
      <ArrowRight size={18} aria-hidden="true" />
    </Button>
  );
}
