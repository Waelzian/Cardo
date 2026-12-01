import { ChevronRight, Search } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { hasPermission, homePathFor } from "@/lib/permissions";
import { AccountMenu } from "./AccountMenu";
import { DeploymentScopeSelect } from "./DeploymentScopeSelect";
import { LanguageToggle } from "./LanguageToggle";
import "./TopBar.css";

const titles: Record<string, { section: MessageKey; page: MessageKey }> = {
  "/overview": { section: "nav.product", page: "nav.overview" },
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
  const { t } = useI18n();
  const { user, logout } = useSession();
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const [query, setQuery] = useState("");
  const search = useRef<HTMLInputElement>(null);
  const crumb = titles[pathname] ?? { section: "nav.product", page: "notFound.title" };
  const canSearch = hasPermission(user, "users.read");
  const isGateway = pathname.startsWith("/gateway");

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== "k") return;
      const target = search.current;
      if (!target || target.closest(".shell")?.querySelector(".shell-drawer[open]")) return;
      event.preventDefault();
      target.focus();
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
    <>
      <div className="shell-crumb">
        <span>{t(crumb.section)}</span>
        <ChevronRight size={14} strokeWidth={1.5} aria-hidden="true" />
        <span aria-current="page">{t(crumb.page)}</span>
      </div>

      {isGateway ? (
        <div className="shell-toolbar-context"><DeploymentScopeSelect /></div>
      ) : canSearch ? (
        <form
          className="shell-toolbar-context shell-search"
          role="search"
          onSubmit={(event) => {
            event.preventDefault();
            const value = query.trim();
            navigate(value ? `/identity/users?search=${encodeURIComponent(value)}` : "/identity/users");
          }}
        >
          <Search size={16} strokeWidth={1.5} aria-hidden="true" />
          <input
            ref={search}
            id="global-search"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            placeholder={t("top.search")}
            aria-label={t("top.search")}
            aria-keyshortcuts="Control+K Meta+K"
          />
          <kbd aria-hidden="true">Ctrl/⌘ K</kbd>
        </form>
      ) : null}

      <LanguageToggle />
      <AccountMenu name={user?.displayName ?? user?.userName ?? "—"} onSignOut={signOut} />
    </>
  );
}
