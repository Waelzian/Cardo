import { Menu, PanelLeftClose, PanelLeftOpen, X } from "lucide-react";
import { useEffect, useId, useRef, useState, type ReactNode } from "react";
import { BrandLogo } from "@/shared/components/brand/BrandLogo";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./AppShell.css";

type NavigationState = { compact: boolean; close: () => void };

type ShellFrameProps = {
  children: ReactNode;
  renderNavigation: (state: NavigationState) => ReactNode;
  toolbar: ReactNode;
  focusMode?: boolean;
};

const compactQuery = "(max-width: 1024px)";
const drawerQuery = "(max-width: 900px)";

export function ShellFrame({ children, renderNavigation, toolbar, focusMode = false }: ShellFrameProps) {
  const { t, lang } = useI18n();
  const [compact, setCompact] = useState(() => window.matchMedia(compactQuery).matches);
  const [mobile, setMobile] = useState(() => window.matchMedia(drawerQuery).matches);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const drawerMode = focusMode || mobile;
  const dialog = useRef<HTMLDialogElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const closeButton = useRef<HTMLButtonElement>(null);
  const railToggle = useRef<HTMLButtonElement>(null);
  const rail = useRef<HTMLDivElement>(null);
  const main = useRef<HTMLElement>(null);
  const backdropPress = useRef(false);
  const breakpointFocus = useRef(false);
  const navId = useId();
  const mainId = useId();

  useEffect(() => {
    const compactMedia = window.matchMedia(compactQuery);
    const drawerMedia = window.matchMedia(drawerQuery);
    const changeCompact = (event: MediaQueryListEvent) => setCompact(event.matches);
    const changeDrawer = (event: MediaQueryListEvent) => {
      if (!focusMode) {
        const active = document.activeElement;
        breakpointFocus.current = Boolean(dialog.current?.open || active === trigger.current || rail.current?.contains(active));
        dialog.current?.close();
        setDrawerOpen(false);
      }
      setMobile(event.matches);
    };
    compactMedia.addEventListener("change", changeCompact);
    drawerMedia.addEventListener("change", changeDrawer);
    return () => {
      compactMedia.removeEventListener("change", changeCompact);
      drawerMedia.removeEventListener("change", changeDrawer);
    };
  }, [focusMode]);

  useEffect(() => {
    if (breakpointFocus.current) {
      (drawerMode ? trigger.current : railToggle.current)?.focus();
      breakpointFocus.current = false;
    } else if (!drawerMode && drawerOpen) {
      // Following a drawer link to a desktop layout removes the trigger.
      setDrawerOpen(false);
      main.current?.focus();
    }
  }, [drawerMode, drawerOpen]);

  function openNavigation() {
    dialog.current?.showModal();
    setDrawerOpen(true);
    closeButton.current?.focus();
  }

  function closeNavigation() {
    if (dialog.current?.open) {
      dialog.current.close();
    }
    setDrawerOpen(false);
    // Native dialog close can leave focus on a hidden control; return it to
    // the trigger once the browser's own restoration has settled.
    window.setTimeout(() => trigger.current?.focus({ preventScroll: true }), 0);
  }

  const Toggle = compact ? PanelLeftOpen : PanelLeftClose;

  return (
    <div className={`shell focus-theme${focusMode ? " shell--focus" : compact && !mobile ? " shell--compact" : ""}`}>
      <a href={`#${mainId}`} className="shell-skip" onClick={(event) => {
        event.preventDefault();
        main.current?.focus();
      }}>
        {t("nav.skipToContent")}
      </a>
      {drawerMode ? (
        <dialog
          id={navId}
          ref={dialog}
          className="shell-drawer"
          aria-label={t("nav.primary")}
          onCancel={(event) => {
            event.preventDefault();
            closeNavigation();
          }}
          onClose={() => setDrawerOpen(false)}
          onPointerDown={(event) => { backdropPress.current = event.target === event.currentTarget; }}
          onClick={(event) => {
            if (backdropPress.current && event.target === event.currentTarget) closeNavigation();
          }}
        >
          <div className="shell-navigation-plane">
            <div className="shell-brand">
              <BrandLogo lang={lang} className="shell-logo" />
              <button ref={closeButton} className="shell-icon-button" type="button" onClick={closeNavigation}
                aria-label={t("nav.collapse")} title={t("nav.collapse")}>
                <X size={20} strokeWidth={1.5} aria-hidden="true" />
              </button>
            </div>
            <div className="shell-navigation-scroll">{renderNavigation({ compact: false, close: closeNavigation })}</div>
            <div className="shell-sidebar-foot"><span>{t("nav.footer")}</span></div>
          </div>
        </dialog>
      ) : (
        <div className="shell-sidebar shell-navigation-plane" ref={rail}>
          <div className="shell-brand"><BrandLogo lang={lang} iconOnly={compact} className="shell-logo" /></div>
          <div className="shell-navigation-scroll" id={navId}>{renderNavigation({ compact, close: closeNavigation })}</div>
          <div className="shell-sidebar-foot">
            {!compact && <span>{t("nav.footer")}</span>}
            <button ref={railToggle} className="shell-icon-button" type="button"
              aria-expanded={!compact} aria-controls={navId} onClick={() => setCompact((value) => !value)}
              aria-label={t(compact ? "nav.expand" : "nav.collapse")} title={t(compact ? "nav.expand" : "nav.collapse")}>
              <Toggle size={18} strokeWidth={1.5} aria-hidden="true" />
            </button>
          </div>
        </div>
      )}
      <div className="shell-main">
        <header className="shell-header">
          {focusMode && <BrandLogo lang={lang} height={24} className="shell-logo" />}
          {drawerMode && (
            <button ref={trigger} className="shell-icon-button" type="button" onClick={openNavigation}
              aria-expanded={drawerOpen} aria-controls={navId} aria-haspopup="dialog"
              aria-label={t("nav.expand")} title={t("nav.expand")}>
              <Menu size={20} strokeWidth={1.5} aria-hidden="true" />
            </button>
          )}
          <div className="shell-toolbar">{toolbar}</div>
        </header>
        <main id={mainId} className="shell-content" tabIndex={-1} ref={main}>{children}</main>
      </div>
    </div>
  );
}
