import { useQuery } from "@tanstack/react-query";
import { Navigate, useLocation } from "react-router-dom";
import { setupApi } from "@/api";
import { useI18n } from "@/i18n/I18nProvider";
import { BootScreen } from "./Guards";
import "./Guards.css";

/**
 * A fresh database must go through /setup; initialized installs never see it.
 * The status call is public and cheap, so it also covers a hard refresh.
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

  if (query.data && !query.data.initialized && pathname !== "/setup") {
    return <Navigate to="/setup" replace />;
  }

  return children;
}
