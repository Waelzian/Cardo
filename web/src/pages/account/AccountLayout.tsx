import { NavLink, Outlet } from "react-router-dom";
import { PortalShell } from "@/components/portal/PortalShell";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";

const tabs = [
  { to: "/account/profile", key: "account.profile" as const },
  { to: "/account/security", key: "account.security" as const },
  { to: "/account/sessions", key: "account.sessions" as const },
  { to: "/account/authorizations", key: "account.authorizations" as const },
];

export function AccountLayout() {
  const { t } = useI18n();
  const { user } = useSession();

  return (
    <PortalShell title={t("account.title")} wide bare>
      <div className="portal-account-head">
        <div>
          <h1>{user?.displayName ?? t("account.title")}</h1>
          <p>
            {user?.userName}
            {user?.email ? ` · ${user.email}` : ""}
          </p>
        </div>
      </div>

      <nav className="portal-nav" aria-label={t("account.title")}>
        {tabs.map((tab) => (
          <NavLink
            key={tab.to}
            to={tab.to}
            className={({ isActive }) => (isActive ? "is-active" : undefined)}
          >
            {t(tab.key)}
          </NavLink>
        ))}
      </nav>

      <Outlet />
    </PortalShell>
  );
}
