import { ChevronRight } from "lucide-react";
import type { GatewayConsumerGroup } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ConsumerGroupsTable({ rows, onSelect }: {
  rows: GatewayConsumerGroup[];
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.consumers.groupsEmpty")} description={t("gateway.consumers.groupsEmptyHint")} />;
  }

  const columns: ResourceColumn<GatewayConsumerGroup>[] = [
    {
      key: "name",
      label: t("common.name"),
      rowHeader: true,
      cell: (group) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(group.id)}>
            {group.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{group.description ?? group.id.slice(0, 8)}</small>
        </div>
      ),
    },
    { key: "consumers", label: t("gateway.consumers.title"), cell: (group) => group.consumerCount },
    { key: "bindings", label: t("gateway.consumers.bindings"), cell: (group) => group.bindingCount },
    { key: "plugins", label: t("gateway.routes.pluginsTitle"), cell: (group) => Object.keys(group.plugins).length },
    {
      key: "status",
      label: t("common.status"),
      cell: (group) => <StatusBadge tone={group.enabled ? "success" : "neutral"}>
        {group.enabled ? t("common.enabled") : t("common.disabled")}
      </StatusBadge>,
    },
  ];

  return <ResourceTable caption={t("gateway.consumers.tabGroups")} rows={rows} columns={columns}
    rowKey={(group) => group.id} />;
}
