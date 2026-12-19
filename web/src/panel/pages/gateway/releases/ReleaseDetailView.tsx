import { ArrowLeft } from "lucide-react";
import type { ChangesetItem, ReleaseDetail as ReleaseDetailData } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { DiffViewer } from "@/shared/components/ui/DiffViewer";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { shortHash, useGatewayLabels } from "../shared/gatewayFormat";
import { ReleaseActions, type ReleaseBusy } from "./ReleaseActions";
import { ReleaseStepsTable } from "./ReleaseStepsTable";

type Props = {
  detail: ReleaseDetailData | undefined;
  loading: boolean;
  error: unknown;
  canPublish: boolean;
  appliedReleaseId: string | null;
  busy: ReleaseBusy;
  onRollback: (note: string | null) => void;
  onRetry: (note: string | null) => void;
  onCancel: () => void;
  onFinalize: () => void;
  onReload: () => void;
  onBack: () => void;
};

function readMessages(value: unknown): string[] {
  if (!Array.isArray(value)) {
    return [];
  }

  return value.flatMap((item) => {
    if (typeof item === "string") {
      return [item];
    }

    if (item && typeof item === "object" && "message" in item) {
      const message = (item as { message?: unknown }).message;
      return typeof message === "string" ? [message] : [];
    }

    return [];
  });
}

/** 发布详情：状态提示、摘要、动作入口与逐步执行记录。 */
export function ReleaseDetailView({
  detail,
  loading,
  error,
  canPublish,
  appliedReleaseId,
  busy,
  onRollback,
  onRetry,
  onCancel,
  onFinalize,
  onReload,
  onBack,
}: Props) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (error && !detail) {
    return (
      <>
        <Button size="small" variant="quiet" onClick={onBack}>
          <ArrowLeft size={16} aria-hidden="true" />{t("gateway.releases.backToList")}
        </Button>
        <div className="f-load-error" role="alert">
          <h2>{t("gateway.releases.loadError")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={onReload}>{t("common.retry")}</Button>
        </div>
      </>
    );
  }

  if (loading || !detail) {
    return (
      <>
        <Button size="small" variant="quiet" onClick={onBack}>
          <ArrowLeft size={16} aria-hidden="true" />{t("gateway.releases.backToList")}
        </Button>
        <DetailSkeleton label={t("common.loading")} rows={5} />
      </>
    );
  }

  const summary = detail.summary;
  const status = labels.release(summary.status);
  const hints: Record<string, string> = {
    rolled_back: t("gateway.releases.detail.rolledBackHint"),
    inconsistent: t("gateway.releases.detail.inconsistentHint"),
    blocked: t("gateway.releases.detail.blockedHint"),
    queued: t("gateway.releases.detail.inProgress"),
    applying: t("gateway.releases.detail.inProgress"),
  };
  const hint = hints[summary.status];
  const warnings = readMessages(detail.validation.warnings);
  const blocking = readMessages(detail.validation.blocking);
  const diff = detail.diff ?? {};
  const diffType = typeof diff.type === "string" ? diff.type : null;
  const diffItems = (Array.isArray(diff.items) ? diff.items : []) as ChangesetItem[];

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.releases.backToList")}
      </Button>

      <WorkspaceHeading
        title={summary.version !== null ? `#${summary.version}` : summary.id.slice(0, 8)}
        description={t("gateway.releases.detail.releaseRecord")}
        status={<GatewayStatusBadge status={status.status}>{status.label}</GatewayStatusBadge>}
      />

      {hint ? <p className="f-notice" role="note">{hint}</p> : null}

      <ReleaseActions
        release={summary}
        canPublish={canPublish}
        appliedReleaseId={appliedReleaseId}
        busy={busy}
        onRollback={onRollback}
        onRetry={onRetry}
        onCancel={onCancel}
        onFinalize={onFinalize}
      />

      <dl className="f-meta">
        <div><dt>{t("gateway.releases.history.table.source")}</dt><dd>{labels.releaseSource(summary.source)}</dd></div>
        <div><dt>{t("gateway.releases.detail.initiator")}</dt><dd>{summary.createdByName ?? shortHash(summary.createdBy, 8)}</dd></div>
        <div><dt>{t("gateway.releases.history.table.created")}</dt><dd>{formatDateTime(summary.createdAt, lang)}</dd></div>
        <div><dt>{t("gateway.releases.detail.started")}</dt><dd>{formatDateTime(summary.startedAt, lang)}</dd></div>
        <div><dt>{t("gateway.releases.detail.completed")}</dt><dd>{formatDateTime(summary.completedAt, lang)}</dd></div>
        <div><dt>{t("gateway.releases.detail.executor")}</dt><dd className="mono">{shortHash(summary.executorId, 12)}</dd></div>
        <div><dt>{t("gateway.releases.detail.target")}</dt><dd className="mono">{shortHash(summary.targetReleaseId, 8)}</dd></div>
        <div><dt>{t("gateway.releases.detail.previous")}</dt><dd className="mono">{shortHash(summary.previousReleaseId, 8)}</dd></div>
      </dl>

      {summary.note ? <p className="f-notice">{summary.note}</p> : null}
      {summary.failureSummary ? <p className="f-form-error" role="alert">{summary.failureSummary}</p> : null}

      {diffType === "rollback" ? (
        <WorkspaceSection title={t("gateway.releases.detail.changes")}>
          <p className="mono">{`#${String(diff.fromVersion ?? "—")} → #${String(diff.toVersion ?? "—")}`}</p>
        </WorkspaceSection>
      ) : diffType === "retry" ? (
        <WorkspaceSection title={t("gateway.releases.detail.changes")}>
          <p className="mono">{t("gateway.releases.detail.retry")}: {shortHash(typeof diff.of === "string" ? diff.of : null, 8)}</p>
        </WorkspaceSection>
      ) : diffItems.length > 0 ? (
        <WorkspaceSection title={t("gateway.releases.detail.changes")}>
          <DiffViewer
            entries={diffItems.map((item) => ({
              key: `${item.kind}-${item.id}`,
              kind: item.kind,
              id: item.id,
              name: item.name,
              change: item.change,
              changes: item.changes,
              before: item.before,
              after: item.after,
            }))}
            kindLabel={labels.changeKind}
            changeLabel={(change) => t(change === "added"
              ? "common.diff.added"
              : change === "removed" ? "common.diff.removed" : "common.diff.modified")}
          />
        </WorkspaceSection>
      ) : null}

      {blocking.length > 0 ? (
        <div className="f-form-error" role="alert">
          <strong>{t("gateway.releases.changes.blocking")}</strong>
          <ul>{blocking.map((message) => <li key={message}>{message}</li>)}</ul>
        </div>
      ) : null}

      {warnings.length > 0 ? (
        <div>
          <strong>{t("gateway.releases.changes.warnings")}</strong>
          <ul>{warnings.map((message) => <li key={message}>{message}</li>)}</ul>
        </div>
      ) : null}

      <WorkspaceSection title={t("gateway.releases.detail.steps")}>
        <ReleaseStepsTable steps={detail.steps} />
      </WorkspaceSection>
    </article>
  );
}
