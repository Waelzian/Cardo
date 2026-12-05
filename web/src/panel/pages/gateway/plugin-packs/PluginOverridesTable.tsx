import type { PluginOverride } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

const positionLabels: Record<string, MessageKey> = {
  route: "gateway.pluginPacks.position.route",
  global: "gateway.pluginPacks.position.global",
  consumer_group: "gateway.pluginPacks.position.consumer_group",
  stream: "gateway.pluginPacks.position.stream",
};

type CatalogPlugin = {
  name: string;
  available: boolean;
  positions: string[];
  warning?: string | null;
  source: string;
};

export function PluginOverridesTable({ plugins, overrides, canWrite, onEdit, onReset }: {
  plugins: CatalogPlugin[];
  overrides: Map<string, PluginOverride>;
  canWrite: boolean;
  onEdit: (plugin: string, current: PluginOverride | null) => void;
  onReset: (plugin: string) => void;
}) {
  const { t } = useI18n();

  if (plugins.length === 0) {
    return <EmptyState title={t("gateway.pluginPacks.noPlugins")} />;
  }

  const columns: ResourceColumn<CatalogPlugin>[] = [
    {
      key: "plugin",
      label: t("gateway.pluginPacks.plugin"),
      rowHeader: true,
      cell: (plugin) => (
        <div className="workspace-record">
          <b className="mono">{plugin.name}</b>
          <small>{plugin.warning ?? plugin.source}</small>
        </div>
      ),
    },
    {
      key: "available",
      label: t("gateway.pluginPacks.available"),
      cell: (plugin) => <StatusBadge tone={plugin.available ? "success" : "warning"}>
        {t(plugin.available ? "gateway.pluginPacks.loaded" : "gateway.pluginPacks.notLoaded")}
      </StatusBadge>,
    },
    {
      key: "positions",
      label: t("gateway.pluginPacks.positions"),
      cell: (plugin) => plugin.positions
        .map((item) => t(positionLabels[item] ?? "gateway.pluginPacks.position.route"))
        .join(" · "),
    },
    {
      key: "override",
      label: t("gateway.pluginPacks.overrideState"),
      cell: (plugin) => {
        const current = overrides.get(plugin.name);
        return current
          ? t(current.enabled ? "gateway.pluginPacks.overrideEnabled" : "gateway.pluginPacks.overrideDisabled")
          : t("gateway.pluginPacks.overrideInherit");
      },
    },
    {
      key: "actions",
      label: "",
      cell: (plugin) => canWrite ? (
        <span className="workspace-inline-actions">
          <Button size="small" variant="secondary"
            onClick={() => onEdit(plugin.name, overrides.get(plugin.name) ?? null)}>
            {t("common.edit")}
          </Button>
          {overrides.get(plugin.name) ? (
            <Button size="small" variant="danger" onClick={() => onReset(plugin.name)}>
              {t("gateway.pluginPacks.resetOverride")}
            </Button>
          ) : null}
        </span>
      ) : null,
    },
  ];

  return <ResourceTable caption={t("gateway.pluginPacks.tabOverrides")} rows={plugins}
    columns={columns} rowKey={(plugin) => plugin.name} />;
}
