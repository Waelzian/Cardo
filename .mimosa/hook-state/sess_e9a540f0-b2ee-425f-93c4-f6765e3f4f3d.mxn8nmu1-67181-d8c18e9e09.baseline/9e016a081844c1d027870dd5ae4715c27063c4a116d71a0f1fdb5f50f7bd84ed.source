import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 多选后的批量操作栏；只在有选中项时出现。 */
export function BatchBar({ count, total, busy, canWrite, onSelectAll, onClear, onDelete, onMove, onChmod, onCompress }: {
  count: number;
  total: number;
  busy: boolean;
  canWrite: boolean;
  onSelectAll: () => void;
  onClear: () => void;
  onDelete: () => void;
  onMove: () => void;
  onChmod: () => void;
  onCompress: () => void;
}) {
  const { t } = useI18n();

  return (
    <div className="servers-batch-bar" role="region" aria-label={t("servers.files.batchTitle")}>
      <strong>{t("servers.files.selectedCount", { count })}</strong>
      <Button size="small" variant="quiet" onClick={count === total && total > 0 ? onClear : onSelectAll}>
        {count === total && total > 0 ? t("servers.files.clearSelection") : t("servers.files.selectAll")}
      </Button>
      {canWrite ? (
        <>
          <Button size="small" variant="quiet" busy={busy} onClick={onChmod}>
            {t("servers.files.chmod")}
          </Button>
          <Button size="small" variant="quiet" busy={busy} onClick={onCompress}>
            {t("servers.files.compress")}
          </Button>
          <Button size="small" variant="quiet" busy={busy} onClick={onMove}>
            {t("servers.files.batchMove")}
          </Button>
          <Button size="small" variant="danger" busy={busy} onClick={onDelete}>
            {t("servers.files.batchDelete")}
          </Button>
        </>
      ) : null}
      <span className="servers-toolbar-spacer" />
      <Button size="small" variant="quiet" onClick={onClear}>{t("servers.files.clearSelection")}</Button>
    </div>
  );
}
