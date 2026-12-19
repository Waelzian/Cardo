import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { serversApi } from "@/panel/api";
import type { Server, ServerFileEntry } from "@/shared/api/types";
import { Input } from "@/shared/components/ui/FormControls";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { TabError } from "../ServerBits";
import { FilesDialogs } from "../files/FilesDialogs";
import { FilesToolbar } from "../files/FilesToolbar";
import { ServerFilesDropZone } from "../files/ServerFilesDropZone";
import { TransferHistoryPanel } from "../files/TransferHistoryPanel";
import { defaultBrowsePath, isRootPath, normalizePath, parentPath } from "../files/pathUtils";
import { fromFileList, type UploadItem } from "../files/uploadTree";
import { activeRootFor, crumbsFor, isAtRoot, normalizedRoots } from "../files/serverFilesView";
import { useFileUploadQueue } from "../files/useFileUploadQueue";
import { useFileOperations, type FilePrompt } from "../files/useFileOperations";
import { capabilityUnavailable, supportsCapability } from "../serverCapabilities";
import { formatBytes, isOnline } from "../serverFormat";

export function ServerFilesTab({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canFiles = hasPermission(user, "servers.files");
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
    setSelected(new Set());
    setQuery("");
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [server.id]);

  useEffect(() => {
    if (roots.length > 0 && isRootPath(path)) {
      setPath(roots[0]);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [roots[0]]);

  const files = useQuery({
    queryKey: ["server-files", server.id, path],
    queryFn: () => serversApi.files.list(server.id, path),
    enabled: canFiles && filesCapable && server.status === "active" && server.filesEnabled,
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["server-files", server.id] });
    setSelected(new Set());
  };

  const ops = useFileOperations(server.id, path, [...selected], invalidate);

  if (!canFiles) {
    return <EmptyState title={t("servers.files.noPermission")} />;
  }

  if (server.status !== "active") {
    return <EmptyState title={t("servers.disabled")} description={t("servers.disabledHint")} />;
  }

  if (!filesCapable) {
    const reason = capabilityUnavailable(t, server, "files");
    return <EmptyState title={reason.title} description={reason.description} />;
  }

  if (!server.filesEnabled) {
    return (
      <>
        <EmptyState title={t("servers.files.disabled")} description={t("servers.files.disabledHint")} />
        <TransferHistoryPanel server={server} />
      </>
    );
  }

  if (files.isError && !files.data) {
    return (
      <>
        <TabError onRetry={() => { void files.refetch(); }} />
        <TransferHistoryPanel server={server} />
      </>
    );
  }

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

  return (
    <>
      <FilesToolbar
        crumbs={crumbs}
        atRoot={atRoot}
        busy={files.isFetching || queue.busy}
        canWrite={canWrite}
        progress={queue.progress}
        selectionCount={selected.size}
        total={rows.length}
        onNavigate={(next) => { setPath(normalizePath(next)); setSelected(new Set()); setQuery(""); }}
        onUp={() => { setPath(atRoot ? activeRoot : parentPath(normPath)); setSelected(new Set()); setQuery(""); }}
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

      {allRows.length > 0 ? (
        <div className="servers-toolbar">
          <Input
            type="search"
            aria-label={t("servers.files.search")}
            placeholder={t("servers.files.search")}
            value={query}
            onChange={(event) => setQuery(event.target.value)}
          />
        </div>
      ) : null}

      {offline ? (
        <p className="servers-note" role="status">{t("servers.files.offline")}</p>
      ) : !canWrite ? (
        <p className="servers-note" role="status">
          {server.readOnly ? t("servers.files.readOnly") : t("servers.files.writeDisabled")}
        </p>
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
        onOpen={(entry) => { setPath(normalizePath(entry.path)); setSelected(new Set()); setQuery(""); }}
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
}
