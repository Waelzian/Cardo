import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { serversApi } from "@/panel/api";
import type { Server, ServerFileEntry } from "@/shared/api/types";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { TabError } from "../ServerBits";
import { ServerFilesTable } from "../ServerFilesTable";
import { FilesDialogs } from "../files/FilesDialogs";
import { FilesToolbar } from "../files/FilesToolbar";
import { TransferHistoryPanel } from "../files/TransferHistoryPanel";
import { breadcrumbs, defaultBrowsePath, isRootPath, parentPath } from "../files/pathUtils";
import { fromDataTransfer, fromFileList, type UploadItem } from "../files/uploadTree";
import { useFileUploadQueue } from "../files/useFileUploadQueue";
import { useFileOperations, type FilePrompt } from "../files/useFileOperations";
import { supportsCapability } from "../serverCapabilities";
import { formatBytes } from "../serverFormat";

export function ServerFilesTab({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canFiles = hasPermission(user, "servers.files");
  const filesCapable = supportsCapability(server, "files");
  const canWrite = canFiles && filesCapable
    && server.status === "active"
    && !server.readOnly
    && server.filesEnabled;

  const roots = server.agent?.filesRoots ?? [];
  const [path, setPath] = useState(() => roots[0] ?? defaultBrowsePath());
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [prompt, setPrompt] = useState<FilePrompt | null>(null);
  const [editing, setEditing] = useState<ServerFileEntry | null>(null);
  const [dragOver, setDragOver] = useState(false);
  const queue = useFileUploadQueue(server.id, path);

  useEffect(() => {
    setPath(server.agent?.filesRoots?.[0] ?? defaultBrowsePath());
    setSelected(new Set());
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
    enabled: canFiles && filesCapable && server.filesEnabled,
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["server-files", server.id] });
    setSelected(new Set());
  };

  const ops = useFileOperations(server.id, path, [...selected], invalidate);

  if (!canFiles) {
    return <EmptyState title={t("servers.files.noPermission")} />;
  }

  if (!supportsCapability(server, "files")) {
    return (
      <EmptyState
        title={t("gateway.capability.reason.capability_unavailable")}
        description={t("gateway.capability.remediation.capability_unavailable")}
      />
    );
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

  const rows = files.data?.entries ?? [];
  const activeRoot = roots
    .filter((root) => path === root || path.startsWith(root.replace(/\/+$/, "") + "/"))
    .sort((left, right) => right.length - left.length)[0] ?? roots[0] ?? "/";
  const atRoot = isRootPath(path) || path === activeRoot;
  const crumbs = activeRoot === "/"
    ? breadcrumbs(path)
    : breadcrumbs(path).filter((crumb) =>
      crumb.path === activeRoot || crumb.path.startsWith(activeRoot.replace(/\/+$/, "") + "/"));
  const selectedEntries = rows.filter((row) => selected.has(row.path));

  function toggle(entry: ServerFileEntry) {
    setSelected((current) => {
      const next = new Set(current);
      if (next.has(entry.path)) {
        next.delete(entry.path);
      } else {
        next.add(entry.path);
      }
      return next;
    });
  }

  async function uploadItems(items: UploadItem[]) {
    if (items.length === 0) {
      return;
    }

    const result = await queue.upload(items);
    if (result.failed === 0) {
      notify("success", t("servers.files.uploadedMany", { count: items.length }));
    } else {
      notify("error", t("servers.files.uploadFailed", { count: result.failed }));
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
        onNavigate={(next) => { setPath(next); setSelected(new Set()); }}
        onUp={() => { setPath(atRoot ? activeRoot : parentPath(path)); setSelected(new Set()); }}
        onRefresh={() => { void files.refetch(); }}
        onMkdir={() => setPrompt({ kind: "mkdir" })}
        onFilesSelected={(list) => {
          const picked = Array.from(list ?? []);
          if (picked.length === 1) {
            ops.lastFileRef.current = picked[0];
            ops.upload.mutate({ file: picked[0], overwrite: false });
            return;
          }
          void uploadItems(fromFileList(list));
        }}
        onFolderSelected={(list) => { void uploadItems(fromFileList(list)); }}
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
        <p className="servers-note" role="status">
          {server.readOnly ? t("servers.files.readOnly") : t("servers.files.writeDisabled")}
        </p>
      ) : null}
      {files.data?.truncated ? (
        <p className="servers-note" role="status">{t("servers.files.truncated")}</p>
      ) : null}

      <section
        aria-busy={files.isFetching}
        className={dragOver ? "servers-drop-zone servers-drop-zone--active" : "servers-drop-zone"}
        onDragOver={(event) => { event.preventDefault(); setDragOver(true); }}
        onDragLeave={() => setDragOver(false)}
        onDrop={(event) => {
          event.preventDefault();
          setDragOver(false);
          if (!canWrite) {
            return;
          }
          void fromDataTransfer(event.dataTransfer.items).then(uploadItems);
        }}
      >
        {files.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={6} />
        ) : rows.length === 0 ? (
          <EmptyState title={t("servers.files.empty")} description={t("servers.files.emptyHint")} />
        ) : (
          <ServerFilesTable
            serverId={server.id}
            rows={rows}
            canWrite={canWrite}
            selected={selected}
            onToggle={toggle}
            onOpen={(entry) => { setPath(entry.path); setSelected(new Set()); }}
            onEdit={setEditing}
            onRename={(entry) => setPrompt({ kind: "rename", entry })}
            onDelete={ops.setPendingDelete}
            onChmod={(entry) => ops.setChmodTarget({ paths: [entry.path], label: entry.name })}
            onExtract={(entry) => setPrompt({ kind: "extract", entry })}
          />
        )}
        {dragOver ? <p className="servers-drop-hint">{t("servers.files.dropHint")}</p> : null}
      </section>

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
