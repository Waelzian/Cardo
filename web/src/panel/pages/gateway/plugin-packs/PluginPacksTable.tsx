import type { PluginPack } from "@/shared/api/types";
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

export function PluginPacksTable({ rows, canWrite, onVersions, onEdit, onDelete }: {
  rows: PluginPack[];
  canWrite: boolean;
  onVersions: (pack: PluginPack) => void;
  onEdit: (pack: PluginPack) => void;
  onDelete: (pack: PluginPack) => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.pluginPacks.empty")} description={t("gateway.pluginPacks.emptyHint")} />;
  }

  const columns: ResourceColumn<PluginPack>[] = [
    {
      key: "name",
      label: t("gateway.pluginPacks.name"),
      rowHeader: true,
      cell: (pack) => (
        <div className="workspace-record">
          <b>{pack.displayName}</b>
          <small className="mono">{pack.name}</small>
        </div>
      ),
    },
    { key: "version", label: t("gateway.pluginPacks.packageVersion"), cell: (pack) => pack.packageVersion },
    {
      key: "positions",
      label: t("gateway.pluginPacks.positions"),
      cell: (pack) => pack.positions
        .map((item) => t(positionLabels[item] ?? "gateway.pluginPacks.position.route"))
        .join(" · "),
    },
    {
      key: "status",
      label: t("gateway.pluginPacks.status"),
      cell: (pack) => <StatusBadge tone={pack.status === "active" ? "success" : "neutral"}>
        {t(pack.status === "active" ? "gateway.pluginPacks.active" : "gateway.pluginPacks.disabled")}
      </StatusBadge>,
    },
    { key: "source", label: t("gateway.pluginPacks.source"), cell: (pack) => pack.source },
    {
      key: "actions",
      label: "",
      cell: (pack) => (
        <span className="workspace-inline-actions">
          <Button size="small" variant="secondary" onClick={() => onVersions(pack)}>
            {t("gateway.pluginPacks.versions")}
          </Button>
          {canWrite ? (
            <>
              {pack.versions.some((version) => version.hasArchive) ? null : (
                <Button size="small" variant="quiet" onClick={() => onEdit(pack)}>{t("common.edit")}</Button>
              )}
              <Button size="small" variant="danger" onClick={() => onDelete(pack)}>{t("common.delete")}</Button>
            </>
          ) : null}
        </span>
      ),
    },
  ];

  return <ResourceTable caption={t("gateway.pluginPacks.tabPacks")} rows={rows} columns={columns}
    rowKey={(pack) => pack.id} />;
}
