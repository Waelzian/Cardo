import { useEffect, type ReactNode } from "react";
import { Navigate, Outlet, useLocation, useNavigate } from "react-router-dom";
import { setUnauthorizedHandler } from "@/panel/api";
import { AppShell } from "@/panel/components/shell/AppShell";
import { useSession } from "@/panel/hooks/panelSession";
import { IdentityUnavailablePage } from "@/panel/pages/auth/IdentityUnavailablePage";
import { NoPanelAccessPage } from "@/panel/pages/auth/NoPanelAccessPage";
import { ForbiddenPage } from "@/panel/pages/NotFoundPage";
import { BootScreen } from "@/shared/components/BootScreen";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission, homePathFor } from "@/shared/lib/permissions";

export function SessionExpiryBridge() {
  const { setUser } = useSession();
  const navigate = useNavigate();
  const location = useLocation();

  useEffect(() => {
    setUnauthorizedHandler((path) => {
      if (
        path === "/api/panel/session"
        || path.startsWith("/api/public/")
        || path.startsWith("/api/setup/")
      ) {
        return;
      }

      setUser(null);

      if (location.pathname.startsWith("/login") || location.pathname.startsWith("/setup")) {
        return;
      }

      const returnUrl = `${location.pathname}${location.search}`;
      navigate(`/login?returnUrl=${encodeURIComponent(returnUrl)}&expired=1`, { replace: true });
    });

    return () => setUnauthorizedHandler(null);
  }, [location.pathname, location.search, navigate, setUser]);

  return null;
}

export function RequirePanelAuth() {
  const { user, loading, unavailable, refresh } = useSession();
  const location = useLocation();
  const { t } = useI18n();

  if (loading) {
    return <BootScreen message={t("common.loading")} />;
  }

  if (unavailable && !user) {
    return <IdentityUnavailablePage onRetry={() => { void refresh(); }} />;
  }

  if (!user) {
    const returnUrl = `${location.pathname}${location.search}`;
    return <Navigate to={`/login?returnUrl=${encodeURIComponent(returnUrl)}`} replace />;
  }

  return <Outlet />;
}

export function PanelIndex() {
  const { user } = useSession();
  return <Navigate to={homePathFor(user)} replace />;
}

export function PanelGate() {
  const { user } = useSession();
  const allowed = [
    "platform.read",
    "users.read",
    "groups.read",
    "roles.read",
    "clients.read",
    "resources.read",
    "signing_keys.read",
    "platform.settings.read",
    "gateway.read",
    "servers.read",
    "apps.read",
    "certificates.read",
    "audit.read",
  ].some((permission) => hasPermission(user, permission));

  return allowed ? <AppShell /> : <NoPanelAccessPage />;
}

export function Guard({ permission, children }: { permission: string; children: ReactNode }) {
  const { user } = useSession();
  return hasPermission(user, permission) ? children : <ForbiddenPage />;
}

/** Route guard that accepts any one of several permissions. */
export function GuardAny({ permissions, children }: { permissions: string[]; children: ReactNode }) {
  const { user } = useSession();
  return permissions.some((permission) => hasPermission(user, permission)) ? children : <ForbiddenPage />;
}

export function LegacyRedirect({ from, to, keepQuery = true }: { from: string; to: string; keepQuery?: boolean }) {
  const { pathname, search } = useLocation();
  const suffix = pathname.slice(from.length);
  return <Navigate to={`${to}${suffix}${keepQuery ? search : ""}`} replace />;
}
