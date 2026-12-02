import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowUp, FolderPlus, RefreshCw, Upload } from "lucide-react";
import { useRef, useState } from "react";
import { ApiError, errorMessage, serversApi } from "@/api";
import type { Server, ServerFileEntry, ServerFileTransfer } from "@/api/types";
import { Button } from "@/components/ui/Button";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { EmptyState, TableSkeleton } from "@/components/ui/Feedback";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { TabError } from "../ServerBits";
import { ServerFilesTable } from "../ServerFilesTable";
import { FilePromptDialog } from "../files/FilePromptDialog";
import { TransferHistoryPanel } from "../files/TransferHistoryPanel";
import { breadcrumbs, defaultBrowsePath, isRootPath, joinPath, parentPath } from "../files/pathUtils";
import { formatBytes } from "../serverFormat";

type Prompt = { kind: "mkdir" } | { kind: "rename"; entry: ServerFileEntry };

export function ServerFilesTab({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canFiles = hasPermission(user, "servers.files");
  const canWrite = canFiles && !server.readOnly && server.filesEnabled;

  const [path, setPath] = useState(() => defaultBrowsePath());
  const [prompt, setPrompt] = useState<Prompt | null>(null);
  const [pendingDelete, setPendingDelete] = useState<ServerFileEntry | null>(null);
  const [pendingOverwrite, setPendingOverwrite] = useState<File | null>(null);
  const [transfer, setTransfer] = useState<ServerFileTransfer | null>(null);
  const uploadRef = useRef<HTMLInputElement>(null);
  const lastFileRef = useRef<File | null>(null);

  const files = useQuery({
    queryKey: ["server-files", server.id, path],
    queryFn: () => serversApi.files.list(server.id, path),
    enabled: canFiles,
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["server-files", server.id] });
  };

  const upload = useMutation({
    mutationFn: (input: { file: File; overwrite: boolean }) =>
      serversApi.files.upload(
        server.id,
        joinPath(path, input.file.name),
        input.file,
        input.overwrite,
      ),
    onSuccess: (result) => {
      setTransfer(result);
      setPendingOverwrite(null);
      notify("success", t("servers.files.uploaded"));
      invalidate();
    },
    onError: (error) => {
      if (error instanceof ApiError && error.code === "file_exists" && lastFileRef.current) {
        setPendingOverwrite(lastFileRef.current);
        return;
      }

      notify("error", errorMessage(error));
    },
  });

  const mkdir = useMutation({
    mutationFn: (name: string) => serversApi.files.mkdir(server.id, joinPath(path, name)),
    onSuccess: () => {
      notify("success", t("servers.files.created"));
      setPrompt(null);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const rename = useMutation({
    mutationFn: (input: { entry: ServerFileEntry; name: string }) =>
      serversApi.files.rename(server.id, input.entry.path, joinPath(path, input.name)),
    onSuccess: () => {
      notify("success", t("servers.files.renamed"));
      setPrompt(null);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const remove = useMutation({
    mutationFn: (entry: ServerFileEntry) =>
      serversApi.files.remove(server.id, entry.path, entry.isDirectory),
    onSuccess: () => {
      notify("success", t("servers.files.deleted"));
      setPendingDelete(null);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (!canFiles) {
    return <EmptyState title={t("servers.files.noPermission")} />;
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

  return (
    <>
      <div className="servers-toolbar">
        <Button size="small" variant="quiet" disabled={isRootPath(path)}
          onClick={() => setPath(parentPath(path))}>
          <ArrowUp size={15} aria-hidden="true" />{t("servers.files.upOneLevel")}
        </Button>
        <Button size="small" variant="quiet" busy={files.isFetching}
          onClick={() => { void files.refetch(); }}>
          <RefreshCw size={15} aria-hidden="true" />{t("servers.files.refresh")}
        </Button>
        <span className="servers-toolbar-spacer" />
        <Button size="small" variant="secondary" disabled={!canWrite}
          onClick={() => setPrompt({ kind: "mkdir" })}>
          <FolderPlus size={15} aria-hidden="true" />{t("servers.files.newFolder")}
        </Button>
        <Button size="small" variant="primary" busy={upload.isPending} disabled={!canWrite}
          onClick={() => uploadRef.current?.click()}>
          <Upload size={15} aria-hidden="true" />{t("servers.files.upload")}
        </Button>
        <input
          ref={uploadRef}
          type="file"
          hidden
          onChange={(event) => {
            const file = event.target.files?.[0];
            event.target.value = "";
            if (file) {
              lastFileRef.current = file;
              upload.mutate({ file, overwrite: false });
            }
          }}
        />
      </div>

      {!canWrite ? (
        <p className="servers-note" role="status">
          {server.readOnly ? t("servers.files.readOnly") : t("servers.files.writeDisabled")}
        </p>
      ) : null}

      {files.data?.truncated ? (
        <p className="servers-note" role="status">{t("servers.files.truncated")}</p>
      ) : null}

      <nav className="servers-breadcrumb" aria-label={t("servers.files.title")}>
        {breadcrumbs(path).map((crumb, index, all) => (
          <span key={crumb.path}>
            <button
              type="button"
              aria-current={index === all.length - 1 ? "true" : undefined}
              onClick={() => setPath(crumb.path)}
            >
              {crumb.label === "/" ? t("servers.files.root") : crumb.label}
            </button>
            {index < all.length - 1 ? <span aria-hidden="true">/</span> : null}
          </span>
        ))}
      </nav>

      <section aria-busy={files.isFetching}>
        {files.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={5} />
        ) : rows.length === 0 ? (
          <EmptyState title={t("servers.files.empty")} description={t("servers.files.emptyHint")} />
        ) : (
          <ServerFilesTable
            serverId={server.id}
            rows={rows}
            canWrite={canWrite}
            onOpen={(entry) => setPath(entry.path)}
            onRename={(entry) => setPrompt({ kind: "rename", entry })}
            onDelete={setPendingDelete}
          />
        )}
      </section>

      {transfer ? (
        <div className="servers-transfer">
          <span>{t("servers.files.transferSummary")}</span>
          <b className="servers-mono">{transfer.path}</b>
          <span>{formatBytes(transfer.sizeBytes)}</span>
        </div>
      ) : null}

      <TransferHistoryPanel server={server} />

      {prompt ? (
        <FilePromptDialog
          title={t(prompt.kind === "mkdir" ? "servers.files.newFolderTitle" : "servers.files.renameTitle")}
          initial={prompt.kind === "rename" ? prompt.entry.name : ""}
          busy={mkdir.isPending || rename.isPending}
          onClose={() => setPrompt(null)}
          onSubmit={(value) => {
            if (prompt.kind === "mkdir") {
              mkdir.mutate(value);
            } else {
              rename.mutate({ entry: prompt.entry, name: value });
            }
          }}
        />
      ) : null}

      {pendingOverwrite ? (
        <ConfirmDialog
          title={t("servers.files.overwriteTitle")}
          message={`${t("servers.files.overwriteConfirm")} ${pendingOverwrite.name}`}
          busy={upload.isPending}
          onConfirm={() => upload.mutate({ file: pendingOverwrite, overwrite: true })}
          onClose={() => setPendingOverwrite(null)}
        />
      ) : null}

      {pendingDelete ? (
        <ConfirmDialog
          title={t("servers.files.deleteTitle")}
          message={t("servers.files.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(pendingDelete)}
          onClose={() => setPendingDelete(null)}
        />
      ) : null}
    </>
  );
}
