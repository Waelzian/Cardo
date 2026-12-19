import { ArrowUp, FolderPlus, FolderUp, RefreshCw, Search, Upload } from "lucide-react";
import { useRef } from "react";
import { Button } from "@/shared/components/ui/Button";
import { Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { BatchBar } from "./BatchBar";

type Crumb = { label: string; path: string };

export function FilesToolbar({
  crumbs,
  atRoot,
  busy,
  canWrite,
  progress,
  selectionCount,
  total,
  query,
  onQuery,
  onNavigate,
  onUp,
  onRefresh,
  onMkdir,
  onFilesSelected,
  onFolderSelected,
  onCancelUpload,
  onSelectAll,
  onClearSelection,
  onBatchDelete,
  onBatchMove,
  onChmod,
  onCompress,
}: {
  crumbs: Crumb[];
  atRoot: boolean;
  busy: boolean;
  canWrite: boolean;
  progress: { name: string; ratio: number; index: number; total: number } | null;
  selectionCount: number;
  total: number;
  query: string;
  onQuery: (value: string) => void;
  onNavigate: (path: string) => void;
  onUp: () => void;
  onRefresh: () => void;
  onMkdir: () => void;
  onFilesSelected: (files: FileList | null) => void;
  onFolderSelected: (files: FileList | null) => void;
  onCancelUpload: () => void;
  onSelectAll: () => void;
  onClearSelection: () => void;
  onBatchDelete: () => void;
  onBatchMove: () => void;
  onChmod: () => void;
  onCompress: () => void;
}) {
  const { t } = useI18n();
  const fileRef = useRef<HTMLInputElement>(null);
  const folderRef = useRef<HTMLInputElement>(null);

  return (
    <>
      <div className="files-toolbar">
        <Button size="small" variant="quiet" disabled={atRoot} onClick={onUp}>
          <ArrowUp size={15} aria-hidden="true" />{t("servers.files.upOneLevel")}
        </Button>
        <Button size="small" variant="quiet" busy={busy} onClick={onRefresh}>
          <RefreshCw size={15} aria-hidden="true" />{t("servers.files.refresh")}
        </Button>
        <div className="files-toolbar__search">
          <Search size={14} aria-hidden="true" />
          <Input
            type="search"
            aria-label={t("servers.files.search")}
            placeholder={t("servers.files.search")}
            value={query}
            onChange={(event) => onQuery(event.target.value)}
          />
        </div>
        <Button size="small" variant="secondary" disabled={!canWrite || busy} onClick={onMkdir}>
          <FolderPlus size={15} aria-hidden="true" />{t("servers.files.newFolder")}
        </Button>
        <Button size="small" variant="secondary" disabled={!canWrite || busy}
          onClick={() => folderRef.current?.click()}>
          <FolderUp size={15} aria-hidden="true" />{t("servers.files.uploadFolder")}
        </Button>
        <Button size="small" variant="primary" disabled={!canWrite || busy}
          onClick={() => fileRef.current?.click()}>
          <Upload size={15} aria-hidden="true" />{t("servers.files.upload")}
        </Button>
        <input
          ref={fileRef}
          type="file"
          hidden
          multiple
          onChange={(event) => {
            const files = event.target.files;
            event.target.value = "";
            onFilesSelected(files);
          }}
        />
        <input
          ref={folderRef}
          type="file"
          hidden
          multiple
          {...({ webkitdirectory: "true", directory: "true" } as Record<string, string>)}
          onChange={(event) => {
            const files = event.target.files;
            event.target.value = "";
            onFolderSelected(files);
          }}
        />
      </div>

      {progress ? (
        <div className="servers-upload-progress" role="status" aria-live="polite">
          <span className="servers-mono">
            {t("servers.files.uploadProgress", { index: progress.index, total: progress.total })}
            {" · "}{progress.name}
          </span>
          <progress max={1} value={progress.ratio} />
          <span className="servers-mono">{Math.round(progress.ratio * 100)}%</span>
          <Button size="small" variant="quiet" onClick={onCancelUpload}>
            {t("servers.files.cancelUpload")}
          </Button>
        </div>
      ) : null}

      <nav className="servers-breadcrumb files-breadcrumb" aria-label={t("servers.files.title")}>
        {crumbs.map((crumb, index, all) => (
          <span key={crumb.path}>
            <button
              type="button"
              aria-current={index === all.length - 1 ? "true" : undefined}
              onClick={() => onNavigate(crumb.path)}
            >
              {crumb.label === "/" ? t("servers.files.root") : crumb.label}
            </button>
            {index < all.length - 1 ? <span aria-hidden="true">/</span> : null}
          </span>
        ))}
      </nav>

      {selectionCount > 0 ? (
        <BatchBar
          count={selectionCount}
          total={total}
          busy={busy}
          canWrite={canWrite}
          onSelectAll={onSelectAll}
          onClear={onClearSelection}
          onDelete={onBatchDelete}
          onMove={onBatchMove}
          onChmod={onChmod}
          onCompress={onCompress}
        />
      ) : null}
    </>
  );
}
