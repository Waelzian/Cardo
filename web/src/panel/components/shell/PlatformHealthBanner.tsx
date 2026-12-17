import { useQuery } from "@tanstack/react-query";
import { healthApi } from "@/panel/api/health";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./AppShell.css";

/** 面板顶部降级条：只展示非健康检查项及修复建议，正常时不占位。 */
export function PlatformHealthBanner() {
  const { t } = useI18n();
  const health = useQuery({
    queryKey: ["platform-health-ready"],
    queryFn: healthApi.ready,
    refetchInterval: 30_000,
    staleTime: 15_000,
    retry: false,
    refetchOnWindowFocus: true,
  });

  const data = health.data;
  if (!data) {
    if (!health.isError) {
      return null;
    }
    return (
      <div className="shell-service-alert shell-health-banner shell-health-banner--danger" role="alert">
        <strong>{t("health.banner.unhealthy")}</strong>
        <ul className="shell-health-list">
          <li><span>{t("common.loadFailed")}</span></li>
        </ul>
      </div>
    );
  }

  if (data.status === "healthy") {
    return null;
  }

  const failing = data.checks.filter((check) => check.status !== "healthy");
  if (failing.length === 0) {
    return null;
  }

  const unhealthy = data.status === "unhealthy";
  return (
    <div
      className={`shell-service-alert shell-health-banner${unhealthy ? " shell-health-banner--danger" : ""}`}
      role="status"
    >
      <strong>
        {unhealthy ? t("health.banner.unhealthy") : t("health.banner.degraded")}
      </strong>
      <ul className="shell-health-list">
        {failing.map((check) => (
          <li key={check.name}>
            <code>{check.code}</code>
            <span>{check.message ?? check.name}</span>
            {check.remediation ? (
              <span className="shell-health-fix">
                {t("health.banner.remediation", { text: check.remediation })}
              </span>
            ) : null}
          </li>
        ))}
      </ul>
    </div>
  );
}
