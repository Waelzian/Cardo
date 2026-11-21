import { Navigate, Outlet, useLocation } from "react-router-dom";
import { BrandLogo } from "@/components/brand/BrandLogo";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import "./Guards.css";

export function BootScreen({ message }: { message?: string }) {
  const { lang } = useI18n();

  return (
    <div className="portal">
      <main className="portal-main">
        <div className="boot">
          <BrandLogo lang={lang} height={26} />
          <div className="loading-block" role="status">
            <span className="spinner" aria-hidden="true" />
            {message}
          </div>
        </div>
      </main>
    </div>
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
