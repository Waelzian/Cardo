import { useQuery } from "@tanstack/react-query";
import { settingsApi } from "@/api";
import { LoadingBlock } from "@/components/layout/Field";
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
    return <LoadingBlock label={t("common.loading")} />;
  }

  if (!info.data) {
    return <div className="notice notice--error">{t("common.loadFailed")}</div>;
  }

  return (
    <section className="section">
      <header className="section-head">
        <div>
          <h2>{t("settings.tabInfo")}</h2>
          <p>{info.data.platformName}</p>
        </div>
      </header>
      <div className="section-body">
        <dl className="meta-grid">
          <div>
            <dt>{t("settings.platform")}</dt>
            <dd>{info.data.platformName}</dd>
          </div>
          <div>
            <dt>{t("settings.version")}</dt>
            <dd className="tnum">{info.data.version}</dd>
          </div>
          <div>
            <dt>{t("settings.database")}</dt>
            <dd className="tnum">{info.data.databaseVersion ?? "—"}</dd>
          </div>
          <div>
            <dt>{t("settings.userCount")}</dt>
            <dd className="tnum">{info.data.userCount}</dd>
          </div>
          <div>
            <dt>{t("settings.uptime")}</dt>
            <dd className="tnum">{formatUptime(info.data.uptimeSeconds, lang)}</dd>
          </div>
          <div>
            <dt>{t("settings.serverTime")}</dt>
            <dd className="tnum">{formatDateTime(info.data.serverTime, lang)}</dd>
          </div>
          <div>
            <dt>{t("settings.initializedAt")}</dt>
            <dd className="tnum">{formatDateTime(info.data.initializedAt, lang)}</dd>
          </div>
          <div>
            <dt>{t("settings.publicBaseUrl")}</dt>
            <dd>{info.data.publicBaseUrl ?? t("settings.publicBaseUrlMissing")}</dd>
          </div>
        </dl>
      </div>
    </section>
  );
}
