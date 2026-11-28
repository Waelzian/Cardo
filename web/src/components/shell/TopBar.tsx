import { ChevronDown, ChevronRight, LogOut, Search, Settings, ShieldCheck, User } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { initials } from "@/lib/format";
import { hasPermission, homePathFor } from "@/lib/permissions";
import { DeploymentScopeSelect } from "./DeploymentScopeSelect";
import "./TopBar.css";

const titles: Record<string, { section: MessageKey; page: MessageKey }> = {
  "/overview": { section: "nav.primary", page: "nav.overview" },
  "/gateway/environments": { section: "nav.gateway", page: "nav.gatewayEnvironments" },
  "/gateway/applications": { section: "nav.gateway", page: "nav.gatewayApplications" },
  "/gateway/routes": { section: "nav.gateway", page: "nav.gatewayRoutes" },
  "/gateway/upstreams": { section: "nav.gateway", page: "nav.gatewayUpstreams" },
  "/gateway/certificates": { section: "nav.gateway", page: "nav.gatewayCertificates" },
  "/gateway/consumers": { section: "nav.gateway", page: "nav.gatewayConsumers" },
  "/gateway/global-plugins": { section: "nav.gateway", page: "nav.gatewayGlobalPlugins" },
  "/gateway/plugin-packs": { section: "nav.gateway", page: "nav.gatewayPluginPacks" },
  "/gateway/native-resources": { section: "nav.gateway", page: "nav.gatewayNativeResources" },
  "/gateway/releases": { section: "nav.gateway", page: "nav.gatewayReleases" },
  "/gateway/drift": { section: "nav.gateway", page: "nav.gatewayDrift" },
  "/identity/users": { section: "nav.identity", page: "nav.users" },
  "/identity/groups": { section: "nav.identity", page: "nav.groups" },
  "/identity/roles": { section: "nav.identity", page: "nav.roles" },
  "/identity/clients": { section: "nav.identity", page: "nav.clients" },
  "/identity/resources": { section: "nav.identity", page: "nav.resources" },
  "/identity/scopes": { section: "nav.identity", page: "nav.scopes" },
  "/identity/signing-keys": { section: "nav.identity", page: "nav.keys" },
  "/identity/certificate-issuers": { section: "nav.platform", page: "nav.certificateIssuers" },
  "/identity/settings": { section: "nav.platform", page: "nav.settings" },
  "/account/profile": { section: "nav.account", page: "nav.accountProfile" },
  "/account/security": { section: "nav.account", page: "nav.accountSecurity" },
  "/account/sessions": { section: "nav.account", page: "nav.accountSessions" },
  "/account/authorizations": { section: "nav.account", page: "nav.accountAuthorizations" },
};

export function TopBar() {
  const { t, lang, setLang } = useI18n();
  const { user, logout } = useSession();
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const [query, setQuery] = useState("");
  const crumb = titles[pathname] ?? { section: "nav.primary", page: "nav.overview" };
  const canSearch = hasPermission(user, "users.read");
  const isGateway = pathname.startsWith("/gateway");

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
        const target = document.getElementById("global-search");
        if (target) {
          event.preventDefault();
          target.focus();
        }
      }
    }

    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  async function signOut() {
    const active = await logout();

    // Full navigation so no in-flight session/profile query can paint the
    // signed-out account before the new active account is fetched.
    window.location.assign(active ? homePathFor(active) : "/login");
  }

  return (
    <header className="top">
      <nav className="top-crumb" aria-label={t("nav.primary")}>
        <span>{t(crumb.section)}</span>
        <ChevronRight size={12} strokeWidth={1.5} aria-hidden="true" />
        <b aria-current="page">{t(crumb.page)}</b>
      </nav>

      {isGateway ? (
        <DeploymentScopeSelect />
      ) : canSearch ? (
        <form
          className="top-search"
          role="search"
          onSubmit={(event) => {
            event.preventDefault();
            const value = query.trim();
            navigate(value ? `/identity/users?search=${encodeURIComponent(value)}` : "/identity/users");
          }}
        >
          <Search size={14} strokeWidth={1.5} aria-hidden="true" />
          <input
            id="global-search"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            placeholder={t("top.search")}
            aria-label={t("top.search")}
          />
          <kbd>⌘K</kbd>
        </form>
      ) : (
        <span className="top-spacer" />
      )}

      <div className="top-lang" role="group" aria-label={t("top.language")}>
        <button type="button" aria-pressed={lang === "zh"} onClick={() => setLang("zh")}>
          中
        </button>
        <button type="button" aria-pressed={lang === "en"} onClick={() => setLang("en")}>
          EN
        </button>
      </div>

      <AccountMenu name={user?.displayName ?? user?.userName ?? "—"} onSignOut={signOut} />
    </header>
  );
}

function AccountMenu({ name, onSignOut }: { name: string; onSignOut: () => void }) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    if (!open) {
      return;
    }

    function onPointerDown(event: MouseEvent) {
      if (rootRef.current && !rootRef.current.contains(event.target as Node)) {
        setOpen(false);
      }
    }

    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        setOpen(false);
      }
    }

    window.addEventListener("mousedown", onPointerDown);
    window.addEventListener("keydown", onKeyDown);
    return () => {
      window.removeEventListener("mousedown", onPointerDown);
      window.removeEventListener("keydown", onKeyDown);
    };
  }, [open]);

  return (
    <div className="account" ref={rootRef}>
      <button
        type="button"
        className="account-trigger"
        aria-expanded={open}
        aria-haspopup="menu"
        onClick={() => setOpen((value) => !value)}
      >
        <span className="account-avatar" aria-hidden="true">
          {initials(name)}
        </span>
        <span className="account-name">{name}</span>
        <ChevronDown size={12} strokeWidth={1.5} aria-hidden="true" />
      </button>

      {open ? (
        <div className="account-menu" role="menu">
          <div className="account-menu-head">
            <span>{t("top.signedInAs")}</span>
            <b>{name}</b>
          </div>
          <Link role="menuitem" to="/account/profile" onClick={() => setOpen(false)}>
            <User size={13} strokeWidth={1.5} aria-hidden="true" />
            {t("top.profile")}
          </Link>
          <Link role="menuitem" to="/account/security" onClick={() => setOpen(false)}>
            <ShieldCheck size={13} strokeWidth={1.5} aria-hidden="true" />
            {t("top.security")}
          </Link>
          <Link role="menuitem" to="/account/sessions" onClick={() => setOpen(false)}>
            <Settings size={13} strokeWidth={1.5} aria-hidden="true" />
            {t("nav.accountSessions")}
          </Link>
          <Link role="menuitem" to="/select-account" onClick={() => setOpen(false)}>
            <User size={13} strokeWidth={1.5} aria-hidden="true" />
            {t("top.switchAccount")}
          </Link>
          <button type="button" role="menuitem" onClick={onSignOut}>
            <LogOut size={13} strokeWidth={1.5} aria-hidden="true" />
            {t("top.signOut")}
          </button>
        </div>
      ) : null}
    </div>
  );
}
