import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDate } from "@/shared/lib/format";

export type GlobalPluginsSection = "plugins" | "metadata";

/** Summary and tabs for the global plugin surface. */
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
  const summary = section === "plugins"
    ? [
        { label: t("gateway.globalPlugins.configuredTitle"), value: pluginConfigured },
        { label: t("gateway.globalPlugins.typedAvailable"), value: typedCount },
        { label: t("gateway.globalPlugins.schemaAvailable"), value: schemaCount },
        { label: t("common.updated"), value: pluginUpdatedAt ? formatDate(pluginUpdatedAt, lang) : "—" },
      ]
    : [
        { label: t("gateway.pluginMetadata.summaryConfigured"), value: metadataConfigured },
        { label: t("gateway.pluginMetadata.summaryAvailable"), value: metadataAvailable },
        { label: t("gateway.pluginMetadata.summaryProbed"), value: metadataProbedAt ? formatDate(metadataProbedAt, lang) : "—" },
        { label: t("common.updated"), value: metadataUpdatedAt ? formatDate(metadataUpdatedAt, lang) : "—" },
      ];

  return (
    <>
      <dl className="f-summary">
        {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
      </dl>
      <FocusTabs
        items={[
          { key: "plugins", label: t("gateway.globalPlugins.title"), count: pluginConfigured },
          { key: "metadata", label: t("gateway.pluginMetadata.tab"), count: metadataConfigured },
        ]}
        value={section}
        onChange={onChange}
        ariaLabel={t("gateway.globalPlugins.title")}
      />
    </>
  );
}
