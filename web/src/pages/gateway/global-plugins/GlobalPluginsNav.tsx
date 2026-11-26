import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { Tabs } from "@/components/layout/Tabs";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDate } from "@/lib/format";

export type GlobalPluginsSection = "plugins" | "metadata";

/** 全局插件页的摘要条与页签，按当前分区切换统计口径。 */
export function GlobalPluginsNav({
  section,
  onChange,
  pluginConfigured,
  typedCount,
  schemaCount,
  pluginUpdatedAt,
  metadataConfigured,
  metadataAvailable,
  metadataProbedAt,
  metadataUpdatedAt,
}: {
  section: GlobalPluginsSection;
  onChange: (section: GlobalPluginsSection) => void;
  pluginConfigured: number;
  typedCount: number;
  schemaCount: number;
  pluginUpdatedAt: string | null;
  metadataConfigured: number;
  metadataAvailable: number;
  metadataProbedAt: string | null;
  metadataUpdatedAt: string | null;
}) {
  const { t, lang } = useI18n();

  return (
    <>
      <SummaryStrip
        items={
          section === "plugins"
            ? [
                { label: t("gateway.globalPlugins.configuredTitle"), value: pluginConfigured },
                { label: t("gateway.globalPlugins.typedAvailable"), value: typedCount },
                { label: t("gateway.globalPlugins.schemaAvailable"), value: schemaCount },
                {
                  label: t("common.updated"),
                  value: pluginUpdatedAt ? formatDate(pluginUpdatedAt, lang) : "—",
                },
              ]
            : [
                {
                  label: t("gateway.pluginMetadata.summaryConfigured"),
                  value: metadataConfigured,
                },
                {
                  label: t("gateway.pluginMetadata.summaryAvailable"),
                  value: metadataAvailable,
                },
                {
                  label: t("gateway.pluginMetadata.summaryProbed"),
                  value: metadataProbedAt ? formatDate(metadataProbedAt, lang) : "—",
                },
                {
                  label: t("common.updated"),
                  value: metadataUpdatedAt ? formatDate(metadataUpdatedAt, lang) : "—",
                },
              ]
        }
      />

      <Tabs
        items={[
          {
            key: "plugins",
            label: t("gateway.globalPlugins.title"),
            count: pluginConfigured,
          },
          {
            key: "metadata",
            label: t("gateway.pluginMetadata.tab"),
            count: metadataConfigured,
          },
        ]}
        value={section}
        onChange={onChange}
        ariaLabel={t("gateway.globalPlugins.title")}
      />
    </>
  );
}
