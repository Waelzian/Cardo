import { Navigate, Outlet, useLocation } from "react-router-dom";
import { BootScreen } from "@/shared/components/BootScreen";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useSession } from "@/portal/hooks/session";

export function RequireAuth() {
  const { user, loading } = useSession();
  const location = useLocation();
  const { t } = useI18n();

  if (loading) {
    return <BootScreen message={t("common.loading")} />;
  }

  if (!user) {
    const returnUrl = `${location.pathname}${location.search}`;
    return <Navigate to={`/login?returnUrl=${encodeURIComponent(returnUrl)}`} replace />;
  }

  return <Outlet />;
}
