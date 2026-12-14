import { ChevronRight } from "lucide-react";
import type { SecurityAuditEvent } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { actorDetail, actorLabel, coverageTone, eventLabel, resultTone, targetLabel, COVERAGE_KEYS, RESULT_KEYS, SOURCE_KEYS } from "./auditFormat";
import "./SecurityAuditPage.css";

export function AuditTable({ items, onSelect }: {
  items: SecurityAuditEvent[];
  onSelect: (event: SecurityAuditEvent) => void;
}) {
  const { t, lang } = useI18n();

  if (items.length === 0) {
    return (
      <EmptyState
        title={t("audit.empty.title")}
        description={t("audit.empty.hint")}
      />
    );
  }

  const columns: ResourceColumn<SecurityAuditEvent>[] = [
    {
      key: "time",
      label: t("audit.table.time"),
      rowHeader: true,
      cell: (event) => (
        <button
          type="button"
          className="audit-row-time"
          onClick={() => onSelect(event)}
          aria-label={`${t("audit.detail.title")}: ${event.action}`}
        >
          <span className="mono">{formatDateTime(event.occurredAt, lang)}</span>
          <ChevronRight size={15} aria-hidden="true" />
        </button>
      ),
    },
    {
      key: "actor",
      label: t("audit.table.actor"),
      cell: (event) => (
        <div className="workspace-record">
          <span>{actorLabel(event)}</span>
          <small>
            {event.actor.type}
            {actorDetail(event) ? ` · ${actorDetail(event)}` : ""}
          </small>
        </div>
      ),
    },
    {
      key: "action",
      label: t("audit.table.action"),
      cell: (event) => <span className="mono">{event.action}</span>,
    },
    {
      key: "target",
      label: t("audit.table.target"),
      cell: (event) => <span className="audit-target">{targetLabel(event)}</span>,
    },
    {
      key: "result",
      label: t("audit.table.result"),
      cell: (event) => (
        <StatusBadge tone={resultTone(event.result)}>
          {eventLabel(t, RESULT_KEYS, event.result)}
        </StatusBadge>
      ),
    },
    {
      key: "coverage",
      label: t("audit.table.coverage"),
      cell: (event) => (
        <StatusBadge tone={coverageTone(event.coverage)}>
          {eventLabel(t, COVERAGE_KEYS, event.coverage)}
        </StatusBadge>
      ),
    },
    {
      key: "source",
      label: t("audit.table.source"),
      cell: (event) => (
        <span className="audit-source">
          {eventLabel(t, SOURCE_KEYS, event.source)}
        </span>
      ),
    },
  ];

  return (
    <ResourceTable
      caption={t("audit.title")}
      rows={items}
      columns={columns}
      rowKey={(event) => `${event.source}:${event.id}`}
    />
  );
}
