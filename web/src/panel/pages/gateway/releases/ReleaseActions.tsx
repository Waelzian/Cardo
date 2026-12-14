import { useState } from "react";
import type { ReleaseSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ReleaseActionDialog } from "./ReleaseActionDialog";

export type ReleaseBusy = {
  rollback: boolean;
  retry: boolean;
  cancel: boolean;
  finalize: boolean;
};

type Props = {
  release: ReleaseSummary;
  canPublish: boolean;
  appliedReleaseId: string | null;
  busy: ReleaseBusy;
  onRollback: (note: string | null) => void;
  onRetry: (note: string | null) => void;
  onCancel: () => void;
  onFinalize: () => void;
};

/** 发布动作入口：按后端状态机决定可见性，并复用同一个说明弹窗。 */
export function ReleaseActions({
  release,
  canPublish,
  appliedReleaseId,
  busy,
  onRollback,
  onRetry,
  onCancel,
  onFinalize,
}: Props) {
  const { t } = useI18n();
  const [rollbackOpen, setRollbackOpen] = useState(false);
  const [retryOpen, setRetryOpen] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [finalizeOpen, setFinalizeOpen] = useState(false);

  const active = release.status === "queued" || release.status === "applying";
  const canCancel = canPublish && active;
  const canRetry = canPublish && Boolean(release.snapshotId)
    && ["blocked", "inconsistent", "rolled_back", "cancelled"].includes(release.status);
  const canFinalize = canPublish && release.status === "inconsistent" && Boolean(release.snapshotId);
  const canRollback = canPublish && release.status === "converged"
    && release.scope === "full" && Boolean(release.snapshotId)
    && release.id !== appliedReleaseId;

  return (
    <>
      <div className="workspace-detail-actions">
        {canCancel ? (
          <Button size="small" variant="danger" busy={busy.cancel} onClick={() => setCancelOpen(true)}>
            {t("gateway.releases.detail.cancel")}
          </Button>
        ) : null}
        {canRetry ? (
          <Button size="small" variant="secondary" busy={busy.retry} onClick={() => setRetryOpen(true)}>
            {t("gateway.releases.detail.retry")}
          </Button>
        ) : null}
        {canFinalize ? (
          <Button size="small" variant="secondary" busy={busy.finalize} onClick={() => setFinalizeOpen(true)}>
            {t("gateway.releases.detail.finalize")}
          </Button>
        ) : null}
        {canRollback ? (
          <Button size="small" variant="primary" busy={busy.rollback} onClick={() => setRollbackOpen(true)}>
            {t("gateway.releases.detail.rollback")}
          </Button>
        ) : null}
      </div>

      {rollbackOpen ? (
        <ReleaseActionDialog
          title={t("gateway.releases.detail.rollback")}
          description={t("gateway.releases.detail.rollbackConfirm")}
          noteLabel={t("gateway.releases.changes.note")}
          noteHint={t("gateway.releases.changes.noteHint")}
          confirmLabel={t("gateway.releases.detail.rollback")}
          busyLabel={t("gateway.releases.detail.rollingBack")}
          busy={busy.rollback}
          onConfirm={(note) => {
            onRollback(note);
            setRollbackOpen(false);
          }}
          onClose={() => setRollbackOpen(false)}
        />
      ) : null}

      {retryOpen ? (
        <ReleaseActionDialog
          title={t("gateway.releases.detail.retry")}
          description={t("gateway.releases.detail.retryConfirm")}
          noteLabel={t("gateway.releases.changes.note")}
          noteHint={t("gateway.releases.changes.noteHint")}
          confirmLabel={t("gateway.releases.detail.retry")}
          busyLabel={t("common.saving")}
          busy={busy.retry}
          onConfirm={(note) => {
            onRetry(note);
            setRetryOpen(false);
          }}
          onClose={() => setRetryOpen(false)}
        />
      ) : null}

      {cancelOpen ? (
        <ConfirmDialog
          title={t("gateway.releases.detail.cancel")}
          message={t("gateway.releases.detail.cancelConfirm")}
          confirmLabel={t("gateway.releases.detail.cancel")}
          busy={busy.cancel}
          onConfirm={() => {
            onCancel();
            setCancelOpen(false);
          }}
          onClose={() => setCancelOpen(false)}
        />
      ) : null}

      {finalizeOpen ? (
        <ConfirmDialog
          title={t("gateway.releases.detail.finalize")}
          message={t("gateway.releases.detail.finalizeConfirm")}
          confirmLabel={t("gateway.releases.detail.finalize")}
          busy={busy.finalize}
          onConfirm={() => {
            onFinalize();
            setFinalizeOpen(false);
          }}
          onClose={() => setFinalizeOpen(false)}
        />
      ) : null}
    </>
  );
}
