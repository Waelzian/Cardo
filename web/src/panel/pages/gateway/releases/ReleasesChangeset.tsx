import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, releasesApi } from "@/panel/api";
import type { Changeset } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { ReleaseActionDialog } from "./ReleaseActionDialog";

const changeTone: Record<string, "success" | "danger" | "info"> = {
  added: "success",
  removed: "danger",
  modified: "info",
};

type Props = {
  depId: string;
  changeset: Changeset | undefined;
  loading: boolean;
  error: unknown;
  canPublish: boolean;
  publishing: boolean;
  onPublish: (note: string | null) => void;
  onReload: () => void;
};

/** 待发布变更：草稿与基线快照的差异、发布前检查与发布入口。 */
export function ReleasesChangeset({
  depId,
  changeset,
  loading,
  error,
  canPublish,
  publishing,
  onPublish,
  onReload,
}: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const labels = useGatewayLabels();
  const [publishOpen, setPublishOpen] = useState(false);
  const [changeFilter, setChangeFilter] = useState<"all" | "added" | "modified" | "removed">("all");
  const precheck = useMutation({
    mutationFn: () => releasesApi.precheck(depId),
    onError: (err) => notify("error", errorMessage(err)),
  });

  if (error && !changeset) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("gateway.releases.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onReload}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading || !changeset) {
    return (
      <>
        <SummarySkeleton label={t("common.loading")} cells={4} />
        <TableSkeleton label={t("common.loading")} columns={3} rows={4} />
      </>
    );
  }

  const summary = [
    { label: t("gateway.releases.changes.count"), value: changeset.changeCount },
    { label: t("gateway.releases.changes.upstreams"), value: changeset.upstreamCount },
    { label: t("gateway.releases.changes.routes"), value: changeset.routeCount },
    { label: t("gateway.releases.changes.policies"), value: changeset.policyCount },
  ];
  const hasChanges = changeset.changeCount > 0;
  const blocked = changeset.blocking.length > 0;
  const canSubmit = canPublish && hasChanges && !blocked;
  const filteredItems = changeFilter === "all"
    ? changeset.items
    : changeset.items.filter((item) => item.change === changeFilter);

  return (
    <>
      {changeset.baseVersion !== null ? (
        <dl className="f-meta">
          <div>
            <dt>{t("gateway.releases.changes.baseVersion")}</dt>
            <dd className="mono">#{changeset.baseVersion}</dd>
          </div>
        </dl>
      ) : null}

      <Summary items={summary} name="gateway-releases" />

      <WorkspaceSection
        title={t("gateway.releases.changes.title")}
        description={t("gateway.releases.changes.hint")}
        actions={
          <div className="workspace-inline-actions">
            <Button
              size="small"
              variant="secondary"
              busy={precheck.isPending}
              onClick={() => precheck.mutate()}
            >
              {precheck.isPending ? t("gateway.releases.changes.prechecking") : t("gateway.releases.changes.precheck")}
            </Button>
            <Button
              size="small"
              variant="primary"
              disabled={!canSubmit || publishing}
              onClick={() => setPublishOpen(true)}
            >
              {publishing ? t("gateway.releases.changes.publishing") : t("gateway.releases.changes.publish")}
            </Button>
          </div>
        }
      >
        {precheck.data ? (
          <p className={precheck.data.canPublish ? "f-notice" : "f-form-error"} role="status">
            {precheck.data.canPublish
              ? t("gateway.releases.changes.precheckOk", {
                  version: precheck.data.apisixVersion ?? "—",
                  plugins: precheck.data.pluginCount,
                })
              : t("gateway.releases.changes.precheckFailed")}
          </p>
        ) : null}

        {blocked ? (
          <div className="f-form-error" role="alert">
            <strong>{t("gateway.releases.changes.blocking")}</strong>
            <ul>
              {changeset.blocking.map((issue) => (
                <li key={issue.code + issue.resourceId}>{issue.message}</li>
              ))}
            </ul>
          </div>
        ) : null}

        {changeset.warnings.length > 0 ? (
          <div>
            <strong>{t("gateway.releases.changes.warnings")}</strong>
            <ul>
              {changeset.warnings.map((warning) => <li key={warning}>{warning}</li>)}
            </ul>
          </div>
        ) : null}

        {hasChanges ? (
          <>
            <div className="workspace-inline-actions" style={{ marginBottom: "var(--c-space-3)" }}>
              {(["all", "added", "modified", "removed"] as const).map((kind) => {
                const count = kind === "all"
                  ? changeset.items.length
                  : changeset.items.filter((i) => i.change === kind).length;
                const labelKey = kind === "all"
                  ? "gateway.releases.changes.filterAll"
                  : kind === "added"
                    ? "gateway.releases.changes.filterAdded"
                    : kind === "modified"
                      ? "gateway.releases.changes.filterModified"
                      : "gateway.releases.changes.filterRemoved";
                return (
                  <Button
                    key={kind}
                    size="small"
                    variant={changeFilter === kind ? "primary" : "quiet"}
                    onClick={() => setChangeFilter(kind)}
                  >
                    {t(labelKey)} ({count})
                  </Button>
                );
              })}
            </div>
            <ul className="workspace-list">
              {filteredItems.map((item) => (
                <li key={`${item.kind}-${item.id}`}>
                  <span className="workspace-record">
                    {item.name}
                    <small className="mono">{item.id}</small>
                  </span>
                  <span className="workspace-tags">
                    <StatusBadge tone={changeTone[item.change] ?? "info"}>{labels.change(item.change)}</StatusBadge>
                    <span>{labels.changeKind(item.kind)}</span>
                  </span>
                </li>
              ))}
            </ul>
          </>
        ) : (
          <EmptyState
            plain
            title={t("gateway.releases.changes.empty")}
            description={t("gateway.releases.changes.emptyHint")}
          />
        )}
      </WorkspaceSection>

      {publishOpen ? (
        <ReleaseActionDialog
          title={t("gateway.releases.changes.publish")}
          description={t("gateway.releases.changes.confirm")}
          noteLabel={t("gateway.releases.changes.note")}
          noteHint={t("gateway.releases.changes.noteHint")}
          confirmLabel={t("gateway.releases.changes.publish")}
          busyLabel={t("gateway.releases.changes.publishing")}
          busy={publishing}
          onConfirm={(note) => {
            onPublish(note);
            setPublishOpen(false);
          }}
          onClose={() => setPublishOpen(false)}
        />
      ) : null}
    </>
  );
}
