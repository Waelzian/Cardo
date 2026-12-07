import { Menu, X } from "lucide-react";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { BrandLogo } from "@/shared/components/brand/BrandLogo";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./AppShell.css";

type ShellFrameProps = {
  children: ReactNode;
  navigation: ReactNode;
  subnav: ReactNode;
  toolbar: ReactNode;
  hasSubnav: boolean;
  moduleLabel?: string;
};

const compactQuery = "(max-width: 1024px)";
const mobileQuery = "(max-width: 900px)";

export function ShellFrame({
  children,
  navigation,
  subnav,
  toolbar,
  hasSubnav,
  moduleLabel,
}: ShellFrameProps) {
  const { t, lang } = useI18n();
  const [compact, setCompact] = useState(() => window.matchMedia(compactQuery).matches);
  const [mobile, setMobile] = useState(() => window.matchMedia(mobileQuery).matches);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const dialog = useRef<HTMLDialogElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const closeButton = useRef<HTMLButtonElement>(null);
  const main = useRef<HTMLElement>(null);
  const moduleMenu = useRef<HTMLDetailsElement>(null);

  useEffect(() => {
    const compactMedia = window.matchMedia(compactQuery);
    const mobileMedia = window.matchMedia(mobileQuery);
    const onCompact = (event: MediaQueryListEvent) => setCompact(event.matches);
    const onMobile = (event: MediaQueryListEvent) => {
      setMobile(event.matches);
      if (!event.matches) {
        dialog.current?.close();
        setDrawerOpen(false);
      }
    };

    compactMedia.addEventListener("change", onCompact);
    mobileMedia.addEventListener("change", onMobile);
    return () => {
      compactMedia.removeEventListener("change", onCompact);
      mobileMedia.removeEventListener("change", onMobile);
    };
  }, []);

  useEffect(() => {
    function closeMenuOnOutside(event: PointerEvent) {
      if (moduleMenu.current?.open && !moduleMenu.current.contains(event.target as Node)) {
        moduleMenu.current.open = false;
      }
    }

    function closeMenuOnEscape(event: KeyboardEvent) {
      if (event.key === "Escape" && moduleMenu.current?.open) {
        moduleMenu.current.open = false;
        moduleMenu.current.querySelector("summary")?.focus();
      }
    }

    document.addEventListener("pointerdown", closeMenuOnOutside);
    document.addEventListener("keydown", closeMenuOnEscape);
    return () => {
      document.removeEventListener("pointerdown", closeMenuOnOutside);
      document.removeEventListener("keydown", closeMenuOnEscape);
    };
  }, []);

  function openDrawer() {
    dialog.current?.showModal();
    setDrawerOpen(true);
    closeButton.current?.focus();
  }

  function closeDrawer() {
    if (dialog.current?.open) {
      dialog.current.close();
    }
    setDrawerOpen(false);
    window.setTimeout(() => trigger.current?.focus({ preventScroll: true }), 0);
  }

  const subnavColumn = hasSubnav && !compact;

  return (
    <div className={`shell chart-canvas${subnavColumn ? " shell--with-subnav" : ""}${mobile ? " shell--mobile" : ""}`}>
      <a
        href="#shell-main"
        className="shell-skip"
        onClick={(event) => {
          event.preventDefault();
          main.current?.focus();
        }}
      >
        {t("nav.skipToContent")}
      </a>

      {!mobile ? (
        <>
          <aside className="shell-primary">
            <div className="shell-brand">
              <BrandLogo lang={lang} iconOnly height={28} />
              <span className="shell-brand-word">CARDO</span>
            </div>
            {navigation}
          </aside>
          {hasSubnav && !compact ? <aside className="shell-secondary">{subnav}</aside> : null}
        </>
      ) : null}

      <div className="shell-main">
        <header className="shell-header">
          {mobile ? (
            <button
              ref={trigger}
              className="shell-icon-button"
              type="button"
              onClick={openDrawer}
              aria-expanded={drawerOpen}
              aria-haspopup="dialog"
              aria-label={t("nav.expand")}
              title={t("nav.expand")}
            >
              <Menu size={20} strokeWidth={1.75} aria-hidden="true" />
            </button>
          ) : null}

          {!mobile && compact && hasSubnav ? (
            <details className="shell-module-menu" ref={moduleMenu}>
              <summary>
                <Menu size={16} strokeWidth={1.75} aria-hidden="true" />
                <span>{moduleLabel ?? t("nav.moduleMenu")}</span>
              </summary>
              <div className="shell-module-menu-panel">{subnav}</div>
            </details>
          ) : null}

          <div className="shell-toolbar">{toolbar}</div>
        </header>

        <main id="shell-main" className="shell-content" tabIndex={-1} ref={main}>
          {children}
        </main>
      </div>

      {mobile ? (
        <dialog
          className="shell-drawer"
          ref={dialog}
          aria-label={t("nav.primary")}
          onCancel={(event) => {
            event.preventDefault();
            closeDrawer();
          }}
          onClose={() => setDrawerOpen(false)}
          onClick={(event) => {
            if (event.target === event.currentTarget) closeDrawer();
          }}
        >
          <div className="shell-drawer-plane">
            <div className="shell-brand">
              <BrandLogo lang={lang} height={24} />
              <button
                ref={closeButton}
                className="shell-icon-button"
                type="button"
                onClick={closeDrawer}
                aria-label={t("nav.collapse")}
                title={t("nav.collapse")}
              >
                <X size={20} strokeWidth={1.75} aria-hidden="true" />
              </button>
            </div>
            <div className="shell-drawer-scroll">
              {navigation}
              {hasSubnav ? subnav : null}
            </div>
          </div>
        </dialog>
      ) : null}
    </div>
  );
}
