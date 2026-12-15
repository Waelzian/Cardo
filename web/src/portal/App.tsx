import { useEffect } from "react";
import { Navigate, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { RequireAuth } from "@/portal/components/RequireAuth";
import { useSession } from "@/portal/hooks/session";
import { setUnauthorizedHandler } from "@/portal/api";
import { AccountLayout } from "@/portal/pages/account/AccountLayout";
import { AuthorizationsPage } from "@/portal/pages/account/AuthorizationsPage";
import { ProfilePage } from "@/portal/pages/account/ProfilePage";
import { SecurityPage } from "@/portal/pages/account/SecurityPage";
import { SessionsPage } from "@/portal/pages/account/SessionsPage";
import { ConsentPage } from "@/portal/pages/ConsentPage";
import { DevicePage } from "@/portal/pages/DevicePage";
import { InvitationPage } from "@/portal/pages/InvitationPage";
import { LoginPage } from "@/portal/pages/LoginPage";
import { PublicNotFoundPage } from "@/portal/pages/NotFoundPage";
import { RegisterPage } from "@/portal/pages/RegisterPage";
import { SelectAccountPage } from "@/portal/pages/SelectAccountPage";
import { StepUpPage } from "@/portal/pages/StepUpPage";
import { EmailChangeVerifyPage, VerifyEmailPage } from "@/portal/pages/VerifyEmailPage";
import { BootScreen } from "@/shared/components/BootScreen";
import { useI18n } from "@/shared/i18n/I18nProvider";

const publicPaths = ["/login", "/register", "/verify-email", "/invite/"];

function SessionExpiryBridge() {
  const { setUser } = useSession();
  const navigate = useNavigate();
  const location = useLocation();

  useEffect(() => {
    setUnauthorizedHandler((path) => {
      // 登录/注册接口本身返回 401 时不跳转，避免在表单上死循环。
      if (path.startsWith("/api/auth/login") || path.startsWith("/api/auth/register")) {
        return;
      }

      setUser(null);

      if (publicPaths.some((item) => location.pathname.startsWith(item))
        || location.pathname.startsWith("/account/email/verify/")) {
        return;
      }

      const returnUrl = `${location.pathname}${location.search}`;
      navigate(`/login?returnUrl=${encodeURIComponent(returnUrl)}&expired=1`, { replace: true });
    });

    return () => setUnauthorizedHandler(null);
  }, [location.pathname, location.search, navigate, setUser]);

  return null;
}

function PortalIndex() {
  const { user, loading } = useSession();
  const { t } = useI18n();

  if (loading) {
    return <BootScreen message={t("common.loading")} />;
  }

  return <Navigate to={user ? "/account/profile" : "/login"} replace />;
}

export default function App() {
  return (
    <>
      <SessionExpiryBridge />
      <Routes>
        <Route path="/" element={<PortalIndex />} />
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
        <Route path="/verify-email" element={<VerifyEmailPage />} />
        <Route path="/verify-email/:token" element={<VerifyEmailPage />} />
        <Route path="/invite/:token" element={<InvitationPage />} />
        <Route path="/account/email/verify/:token" element={<EmailChangeVerifyPage />} />

        <Route element={<RequireAuth />}>
          <Route path="/select-account" element={<SelectAccountPage />} />
          <Route path="/consent" element={<ConsentPage />} />
          <Route path="/device" element={<DevicePage />} />
          <Route path="/step-up" element={<StepUpPage />} />

          <Route path="/account" element={<AccountLayout />}>
            <Route index element={<Navigate to="profile" replace />} />
            <Route path="profile" element={<ProfilePage />} />
            <Route path="security" element={<SecurityPage />} />
            <Route path="sessions" element={<SessionsPage />} />
            <Route path="authorizations" element={<AuthorizationsPage />} />
          </Route>
        </Route>

        <Route path="*" element={<PublicNotFoundPage />} />
      </Routes>
    </>
  );
}
