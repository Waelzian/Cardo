import { useQuery } from "@tanstack/react-query";
import { Navigate, useLocation } from "react-router-dom";
import { setupApi } from "@/panel/api";
import { BootScreen } from "@/shared/components/BootScreen";
import { useI18n } from "@/shared/i18n/I18nProvider";

/**
 * 控制面未初始化时强制进入 /setup；已初始化的安装不再看到向导。
 * 状态是公开接口，硬刷新也会重新判断。
 */
export function SetupGate({ children }: { children: React.ReactNode }) {
  const { pathname } = useLocation();
  const { t } = useI18n();
  const query = useQuery({
    queryKey: ["setup-status"],
    queryFn: setupApi.status,
    retry: false,
    staleTime: 30_000,
  });

  if (query.isLoading) {
    return <BootScreen message={t("common.loading")} />;
  }

  if (query.data && !query.data.controlInitialized && pathname !== "/setup") {
    return <Navigate to="/setup" replace />;
  }

  return children;
}
