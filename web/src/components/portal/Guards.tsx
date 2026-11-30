import { Navigate, Outlet, useLocation } from "react-router-dom";
import { FocusPortalShell } from "@/components/portal/FocusTask";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import "./Guards.css";

export function BootScreen({ message }: { message?: string }) {
  return (
    <FocusPortalShell>
      <div className="focus-boot" role="status">
        <span className="focus-boot__spinner" aria-hidden="true" />
        <span>{message}</span>
      </div>
    </FocusPortalShell>
  );
}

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
