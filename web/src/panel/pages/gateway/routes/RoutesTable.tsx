import { ChevronRight } from "lucide-react";
import type { GatewayRoute } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function RoutesTable({ rows, selectedId, onSelect, onCreate }: {
  rows: GatewayRoute[];
  selectedId: string | null;
  onSelect: (id: string) => void;
  onCreate?: () => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();
  if (rows.length === 0) {
    return <EmptyState title={t("gateway.routes.empty")} description={t("gateway.routes.emptyHint")}
      action={onCreate && <Button variant="secondary" size="small" onClick={onCreate}>{t("gateway.routes.emptyCreate")}</Button>} />;
  }

  const columns: ResourceColumn<GatewayRoute>[] = [
    { key: "name", label: t("gateway.routes.table.name"), rowHeader: true, cell: (row) => (
      <div className="routes-record">
        <button type="button" id={`route-${row.id}`} aria-current={row.id === selectedId ? "true" : undefined}
          className="routes-record-link" onClick={() => onSelect(row.id)}>
          {row.name}<ChevronRight size={16} aria-hidden="true" />
        </button>
        <small>{row.applicationName} · {labels.routeKind(row.kind)}</small>
      </div>
    ) },
    { key: "matching", label: t("gateway.routes.table.matching"), cell: (row) => {
      const methods = row.methods.length > 0 ? ` · ${row.methods.join("/")}` : "";
      const matching = row.kind === "stream"
        ? `:${row.serverPort ?? "—"}${row.sni ? ` · ${row.sni}` : ""}${row.snis.length ? ` · ${t("gateway.routes.sniCount", { count: row.snis.length })}` : ""}`
        : `${row.paths.map((path) => path.value).join(", ") || "—"}${methods}`;
      return <code>{matching}</code>;
    } },
    { key: "protection", label: t("gateway.routes.table.protection"), cell: (row) => (
      <>
        <StatusBadge>{labels.protection(row.protection)}</StatusBadge>
        {row.consumerBinding && <small className="routes-binding-sub">
          {row.consumerBinding.consumerGroupName ?? row.consumerBinding.consumerNames.join(", ")}
        </small>}
      </>
    ) },
    { key: "upstream", label: t("gateway.routes.table.upstream"), cell: (row) => row.upstreamClusterName },
    { key: "status", label: t("gateway.routes.draftStatus"), cell: (row) => (
      <StatusBadge>{t(row.enabled ? "common.enabled" : "common.disabled")}</StatusBadge>
    ) },
  ];
  return <ResourceTable caption={t("gateway.routes.title")} rows={rows} columns={columns} rowKey={(row) => row.id} />;
}
