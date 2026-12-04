import { NavLink, Outlet, useNavigate } from "react-router-dom";
import { FocusPortalShell } from "@/shared/components/focus/FocusTask";
import { useSession } from "@/portal/hooks/session";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { initials } from "@/shared/lib/format";
import "./AccountWorkspace.css";

const tabs = [
  { to: "/account/profile", key: "account.profile" as const },
  { to: "/account/security", key: "account.security" as const },
  { to: "/account/sessions", key: "account.sessions" as const },
  { to: "/account/authorizations", key: "account.authorizations" as const },
];

export function AccountLayout() {
  const { t } = useI18n();
  const { user, logout } = useSession();
  const navigate = useNavigate();

  async function signOut() {
    await logout();
    navigate("/login", { replace: true });
  }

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
          <button type="button" className="account-nav__back" onClick={() => { void signOut(); }}>
            {t("account.signOut")}
          </button>
        </nav>

        <Outlet />
      </div>
    </FocusPortalShell>
  );
}
