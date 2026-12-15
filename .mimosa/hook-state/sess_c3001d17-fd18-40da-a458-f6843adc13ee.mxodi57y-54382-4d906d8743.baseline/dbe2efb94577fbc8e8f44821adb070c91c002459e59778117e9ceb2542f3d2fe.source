import { ChevronRight } from "lucide-react";
import type { GatewayConsumer } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ConsumersTable({ rows, onSelect }: {
  rows: GatewayConsumer[];
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.consumers.empty")} description={t("gateway.consumers.emptyHint")} />;
  }

  const columns: ResourceColumn<GatewayConsumer>[] = [
    {
      key: "username",
      label: "username",
      rowHeader: true,
      cell: (consumer) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(consumer.id)}>
            {consumer.username}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{consumer.displayName} · {consumer.id.slice(0, 8)}</small>
        </div>
      ),
    },
    { key: "group", label: t("gateway.consumers.group"), cell: (consumer) => consumer.consumerGroupName ?? "—" },
    { key: "credentials", label: t("gateway.consumers.credentials"), cell: (consumer) => consumer.credentialCount },
    { key: "bindings", label: t("gateway.consumers.bindings"), cell: (consumer) => consumer.bindingCount },
    {
      key: "status",
      label: t("common.status"),
      cell: (consumer) => <StatusBadge tone={consumer.enabled ? "success" : "neutral"}>
        {consumer.enabled ? t("common.enabled") : t("common.disabled")}
      </StatusBadge>,
    },
  ];

  return <ResourceTable caption={t("gateway.consumers.title")} rows={rows} columns={columns}
    rowKey={(consumer) => consumer.id} />;
}
