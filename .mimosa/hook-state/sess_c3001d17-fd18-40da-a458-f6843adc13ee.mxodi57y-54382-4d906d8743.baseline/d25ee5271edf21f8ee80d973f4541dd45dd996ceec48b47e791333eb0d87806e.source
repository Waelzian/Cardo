import { ChevronRight } from "lucide-react";
import type { NativeResource } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export const nativeKey = (resource: NativeResource) => `${resource.kind}:${resource.resourceId}`;

export function NativeResourcesTable({ rows, onSelect }: {
  rows: NativeResource[];
  onSelect: (resource: NativeResource) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.nativeResources.empty")} description={t("gateway.nativeResources.emptyHint")} />;
  }

  const columns: ResourceColumn<NativeResource>[] = [
    {
      key: "resource",
      label: t("gateway.nativeResources.table.resource"),
      rowHeader: true,
      cell: (resource) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(resource)}>
            {resource.resourceId}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{resource.secretFields.length > 0
            ? `${resource.secretFields.length} ${t("gateway.nativeResources.leaf.secretFields")}`
            : "—"}</small>
        </div>
      ),
    },
    { key: "kind", label: t("gateway.nativeResources.table.kind"), cell: (resource) => <StatusBadge>{resource.kind}</StatusBadge> },
    { key: "source", label: t("gateway.nativeResources.table.source"), cell: (resource) => t(`gateway.nativeResources.source.${resource.source}`) },
    { key: "dependencies", label: t("gateway.nativeResources.table.dependencies"), cell: (resource) => resource.dependencies.length },
    {
      key: "status",
      label: t("gateway.nativeResources.table.status"),
      cell: (resource) => <StatusBadge tone={resource.enabled ? "success" : "neutral"}>
        {t(`gateway.nativeResources.status.${resource.enabled ? "enabled" : "disabled"}`)}
      </StatusBadge>,
    },
    { key: "updated", label: t("gateway.nativeResources.table.updated"), cell: (resource) => formatDateTime(resource.updatedAt, lang) },
  ];

  return <ResourceTable caption={t("gateway.nativeResources.title")} rows={rows} columns={columns}
    rowKey={(resource) => nativeKey(resource)} />;
}
