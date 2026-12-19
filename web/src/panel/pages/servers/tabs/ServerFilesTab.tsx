import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { serversApi } from "@/panel/api";
import type { Server, ServerFileEntry } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { FileRootsTree } from "../files/FileRootsTree";
import { FilesDialogs } from "../files/FilesDialogs";
import { FilesToolbar } from "../files/FilesToolbar";
import { ServerFilesDropZone } from "../files/ServerFilesDropZone";
import { ServerFilesGate } from "../files/ServerFilesGate";
import { TransferHistoryPanel } from "../files/TransferHistoryPanel";
import { defaultBrowsePath, isRootPath, normalizePath, parentPath } from "../files/pathUtils";
import { fromFileList, type UploadItem } from "../files/uploadTree";
import { activeRootFor, crumbsFor, isAtRoot, normalizedRoots } from "../files/serverFilesView";
import { useFileUploadQueue } from "../files/useFileUploadQueue";
import { useFileOperations, type FilePrompt } from "../files/useFileOperations";
import { supportsCapability } from "../serverCapabilities";
import { formatBytes, isOnline } from "../serverFormat";
import "../files/filesExplorer.css";

export function ServerFilesTab({ server, onEditServer }: { server: Server; onEditServer?: () => void }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canFiles = hasPermission(user, "servers.files");
  const canManage = hasPermission(user, "servers.write");
  const filesCapable = supportsCapability(server, "files");
  const offline = !isOnline(server);
  const canWrite = canFiles && filesCapable && server.status === "active"
    && !server.readOnly && server.filesEnabled && !offline;

  const roots = normalizedRoots(server.agent?.filesRoots);
  const [path, setPath] = useState(() => normalizePath(roots[0] ?? defaultBrowsePath()));
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [prompt, setPrompt] = useState<FilePrompt | null>(null);
  const [editing, setEditing] = useState<ServerFileEntry | null>(null);
  const [query, setQuery] = useState("");
  const queue = useFileUploadQueue(server.id, path);

  useEffect(() => {
    setPath(normalizePath(server.agent?.filesRoots?.[0] ?? defaultBrowsePath()));
    setSelected(new Set()); setQuery("");
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [server.id]);

  useEffect(() => {
    if (roots.length > 0 && isRootPath(path)) { setPath(roots[0]); }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [roots[0]]);

  const files = useQuery({
    queryKey: ["server-files", server.id, path],
    queryFn: () => serversApi.files.list(server.id, path),
    enabled: canFiles && filesCapable && server.status === "active"
      && server.filesEnabled && !offline,
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["server-files", server.id] });
    setSelected(new Set());
  };
  const ops = useFileOperations(server.id, path, [...selected], invalidate);
  const settingsAction = canManage && onEditServer ? (
    <Button size="small" variant="secondary" onClick={onEditServer}>
      {t("servers.files.openSettings")}
    </Button>
  ) : undefined;

  const allRows = files.data?.entries ?? [];
  const trimmedQuery = query.trim().toLowerCase();
  const rows = trimmedQuery
    ? allRows.filter((entry) => entry.name.toLowerCase().includes(trimmedQuery))
    : allRows;
  const normPath = normalizePath(path);
  const activeRoot = activeRootFor(normPath, roots);
  const atRoot = isAtRoot(normPath, activeRoot);
  const crumbs = crumbsFor(normPath, activeRoot);
  const selectedEntries = rows.filter((row) => selected.has(row.path));

  function navigate(next: string) {
    setPath(normalizePath(next));
    setSelected(new Set());
    setQuery("");
  }

  function toggle(entry: ServerFileEntry) {
    setSelected((current) => {
      const next = new Set(current);
      if (next.has(entry.path)) { next.delete(entry.path); } else { next.add(entry.path); }
      return next;
    });
  }

  async function uploadItems(items: UploadItem[]) {
    if (items.length === 0 || queue.busy) {
      return;
    }

    const result = await queue.upload(items);
    if (result.cancelled) {
      notify("info", t("servers.files.uploadCancelled"));
    } else if (result.failed === 0) {
      notify("success", t("servers.files.uploadedMany", { count: items.length }));
    } else {
      const detail = result.errors.slice(0, 3).join("; ");
      notify("error", `${t("servers.files.uploadFailed", { count: result.failed })}${detail ? ` ${detail}` : ""}`);
    }
    invalidate();
  }

  const content = (
    <>
      <div className="files-explorer">
        <aside className="files-sidebar">
          <FileRootsTree
            serverId={server.id}
            roots={roots}
            activePath={normPath}
            onNavigate={navigate}
          />
          <div className="files-sidebar__stats">
            <strong>{t("servers.files.stats")}</strong>
            <span>{t("servers.files.itemCount", { count: rows.length })}</span>
            {selected.size > 0 ? (
              <span>{t("servers.files.selectedShort", { count: selected.size })}</span>
            ) : null}
            <StatusBadge tone={canWrite ? "success" : "warning"}>
              {t(canWrite ? "servers.files.writableBadge" : "servers.files.readOnlyBadge")}
            </StatusBadge>
          </div>
        </aside>
        <div className="files-main">
          <FilesToolbar
            crumbs={crumbs}
            atRoot={atRoot}
            busy={files.isFetching || queue.busy}
            canWrite={canWrite}
            progress={queue.progress}
            selectionCount={selected.size}
            total={rows.length}
            query={query}
            onQuery={setQuery}
            onNavigate={navigate}
            onUp={() => navigate(atRoot ? activeRoot : parentPath(normPath))}
            onRefresh={() => { void files.refetch(); }}
            onMkdir={() => setPrompt({ kind: "mkdir" })}
            onFilesSelected={(list) => {
              if (queue.busy) { return; }
              const picked = Array.from(list ?? []);
              if (picked.length === 1) {
                ops.lastFileRef.current = picked[0];
                ops.upload.mutate({ file: picked[0], overwrite: false });
                return;
              }
              void uploadItems(fromFileList(list));
            }}
            onFolderSelected={(list) => { void uploadItems(fromFileList(list)); }}
            onCancelUpload={queue.cancel}
            onSelectAll={() => setSelected(new Set(rows.map((row) => row.path)))}
            onClearSelection={() => setSelected(new Set())}
            onBatchDelete={() => ops.setBatchDelete(true)}
            onBatchMove={() => setPrompt({ kind: "move" })}
            onChmod={() => ops.setChmodTarget({
              paths: selectedEntries.map((entry) => entry.path),
              label: t("servers.files.selectedCount", { count: selected.size }),
            })}
            onCompress={() => ops.setCompressPaths(selectedEntries.map((entry) => entry.path))}
          />

          {!canWrite ? (
            <div className="files-notice">
              <p className="servers-note" role="status">
                {server.readOnly ? t("servers.files.readOnly") : t("servers.files.writeDisabled")}
              </p>
              {server.readOnly ? settingsAction : null}
            </div>
          ) : null}
          {files.data?.truncated ? (
            <p className="servers-note" role="status">{t("servers.files.truncated")}</p>
          ) : null}
          <ServerFilesDropZone
            serverId={server.id}
            rows={rows}
            loading={files.isLoading}
            fetching={files.isFetching}
            canWrite={canWrite}
            uploadBusy={queue.busy}
            selected={selected}
            onUploadItems={uploadItems}
            onToggle={toggle}
            onOpen={(entry) => navigate(entry.path)}
            onEdit={setEditing}
            onRename={(entry) => setPrompt({ kind: "rename", entry })}
            onDelete={ops.setPendingDelete}
            onChmod={(entry) => ops.setChmodTarget({ paths: [entry.path], label: entry.name })}
            onExtract={(entry) => setPrompt({ kind: "extract", entry })}
          />

          {ops.uploadResult ? (
            <div className="servers-transfer">
              <span>{t("servers.files.transferSummary")}</span>
              <b className="servers-mono">{ops.uploadResult.path}</b>
              <span>{formatBytes(ops.uploadResult.sizeBytes)}</span>
            </div>
          ) : null}
        </div>
      </div>
      <TransferHistoryPanel server={server} />

      <FilesDialogs
        server={server}
        canWrite={canWrite}
        path={path}
        rows={rows}
        selectedCount={selected.size}
        prompt={prompt}
        setPrompt={setPrompt}
        editing={editing}
        setEditing={setEditing}
        ops={ops}
        invalidate={invalidate}
      />
    </>
  );

  return (
    <ServerFilesGate
      server={server}
      canFiles={canFiles}
      canManage={canManage}
      filesCapable={filesCapable}
      offline={offline}
      rootsCount={roots.length}
      filesError={files.isError}
      filesHasData={Boolean(files.data)}
      onRetry={() => { void files.refetch(); }}
      onEditServer={onEditServer}
    >
      {content}
    </ServerFilesGate>
  );
}
