import { useQuery } from "@tanstack/react-query";
import { settingsApi } from "@/api";
import { WorkspaceSection } from "@/components/layout/FocusWorkspace";
import { Button } from "@/components/ui/Button";
import { ListSkeleton } from "@/components/ui/Feedback";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime, formatUptime } from "@/lib/format";

export function PlatformInfoPanel() {
  const { t, lang } = useI18n();
  const info = useQuery({
    queryKey: ["platform-info"],
    queryFn: settingsApi.info,
    staleTime: 15_000,
    refetchInterval: 30_000,
  });

  if (info.isLoading) {
    return <ListSkeleton label={t("common.loading")} rows={4} />;
  }

  if (!info.data) {
    return (
      <div className="f-load-error" role="alert">
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={() => { void info.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  return (
    <WorkspaceSection title={t("settings.tabInfo")} description={info.data.platformName}>
      <dl className="f-meta">
        <div><dt>{t("settings.platform")}</dt><dd>{info.data.platformName}</dd></div>
        <div><dt>{t("settings.version")}</dt><dd>{info.data.version}</dd></div>
        <div><dt>{t("settings.database")}</dt><dd>{info.data.databaseVersion ?? "—"}</dd></div>
        <div><dt>{t("settings.userCount")}</dt><dd>{info.data.userCount}</dd></div>
        <div><dt>{t("settings.uptime")}</dt><dd>{formatUptime(info.data.uptimeSeconds, lang)}</dd></div>
        <div><dt>{t("settings.serverTime")}</dt><dd>{formatDateTime(info.data.serverTime, lang)}</dd></div>
        <div><dt>{t("settings.initializedAt")}</dt><dd>{formatDateTime(info.data.initializedAt, lang)}</dd></div>
        <div>
          <dt>{t("settings.publicBaseUrl")}</dt>
          <dd>{info.data.publicBaseUrl ?? t("settings.publicBaseUrlMissing")}</dd>
        </div>
      </dl>
    </WorkspaceSection>
  );
}
