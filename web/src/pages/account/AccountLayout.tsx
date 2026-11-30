import { Link, NavLink, Outlet } from "react-router-dom";
import { FocusPortalShell } from "@/components/portal/FocusTask";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { initials } from "@/lib/format";
import { hasPermission } from "@/lib/permissions";
import "./AccountWorkspace.css";

const tabs = [
  { to: "/account/profile", key: "account.profile" as const },
  { to: "/account/security", key: "account.security" as const },
  { to: "/account/sessions", key: "account.sessions" as const },
  { to: "/account/authorizations", key: "account.authorizations" as const },
];

export function AccountLayout() {
  const { t } = useI18n();
  const { user } = useSession();
  const showBack = user ? hasPermission(user, "platform.read") : false;

  return (
    <FocusPortalShell wide>
      <div className="f-portal-page account-page">
        <header className="account-heading">
          <span className="account-monogram" aria-hidden="true">{initials(user?.displayName ?? "")}</span>
          <div>
            <h1>{user?.displayName ?? t("account.title")}</h1>
            <p>
              {user?.userName}
              {user?.email ? ` · ${user.email}` : ""}
            </p>
          </div>
        </header>

        <nav className="account-nav" aria-label={t("account.title")}>
          {tabs.map((tab) => (
            <NavLink key={tab.to} to={tab.to}>
              {t(tab.key)}
            </NavLink>
          ))}
          {showBack ? (
            <Link className="account-nav__back" to="/overview">{t("nav.backToPanel")}</Link>
          ) : null}
        </nav>

        <Outlet />
      </div>
    </FocusPortalShell>
  );
}
