import type { Server, ServerFileEntry } from "@/shared/api/types";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ChmodDialog } from "./ChmodDialog";
import { CompressDialog } from "./CompressDialog";
import { FileEditorDialog } from "./FileEditorDialog";
import { FilePromptDialog } from "./FilePromptDialog";
import { normalizePath, joinPath } from "./pathUtils";
import type { FilePrompt, useFileOperations } from "./useFileOperations";

type Operations = ReturnType<typeof useFileOperations>;

/** 文件页签的全部弹层：重命名/移动/解压、权限、压缩、覆盖、编辑与删除确认。 */
export function FilesDialogs({
  server,
  canWrite,
  path,
  rows,
  selectedCount,
  prompt,
  setPrompt,
  editing,
  setEditing,
  ops,
  invalidate,
}: {
  server: Server;
  canWrite: boolean;
  path: string;
  rows: ServerFileEntry[];
  selectedCount: number;
  prompt: FilePrompt | null;
  setPrompt: (prompt: FilePrompt | null) => void;
  editing: ServerFileEntry | null;
  setEditing: (entry: ServerFileEntry | null) => void;
  ops: Operations;
  invalidate: () => void;
}) {
  const { t } = useI18n();

  return (
    <>
      {prompt ? (() => {
        const absolute = prompt.kind === "move" || prompt.kind === "extract";
        return (
          <FilePromptDialog
            title={t(
              prompt.kind === "mkdir" ? "servers.files.newFolderTitle"
                : prompt.kind === "rename" ? "servers.files.renameTitle"
                  : prompt.kind === "move" ? "servers.files.moveTitle"
                    : "servers.files.extractTitle",
            )}
            initial={prompt.kind === "rename" ? prompt.entry.name
              : prompt.kind === "move" ? normalizePath(path)
                : prompt.kind === "extract" ? normalizePath(`${prompt.entry.path}.extracted`) : ""}
            requireAbsolute={absolute}
            hint={absolute ? t("servers.files.absolutePathHint") : undefined}
            placeholder={absolute ? "/srv/app" : undefined}
            busy={ops.promptOp.isPending}
            onClose={() => setPrompt(null)}
            onSubmit={(value) => ops.promptOp.mutate({ prompt, value }, {
              onSuccess: () => setPrompt(null),
            })}
          />
        );
      })() : null}

      {ops.chmodTarget ? (
        <ChmodDialog
          busy={ops.chmod.isPending}
          onSubmit={(mode, recursive) => ops.chmod.mutate({ mode, recursive })}
          onClose={() => ops.setChmodTarget(null)}
        />
      ) : null}

      {ops.compressPaths ? (
        <CompressDialog
          defaultName={ops.compressPaths.length === 1
            ? (rows.find((row) => row.path === ops.compressPaths?.[0])?.name ?? "archive")
            : `${path.split("/").filter(Boolean).pop() ?? "archive"}-bundle`}
          busy={ops.compress.isPending}
          onSubmit={(destination, format) => ops.compress.mutate({
            destination: joinPath(path, destination),
            format,
          })}
          onClose={() => ops.setCompressPaths(null)}
        />
      ) : null}

      {ops.pendingOverwrite ? (
        <ConfirmDialog
          title={t("servers.files.overwriteTitle")}
          message={`${t("servers.files.overwriteConfirm")} ${ops.pendingOverwrite.name}`}
          busy={ops.upload.isPending}
          onConfirm={() => ops.upload.mutate({ file: ops.pendingOverwrite!, overwrite: true })}
          onClose={() => ops.setPendingOverwrite(null)}
        />
      ) : null}

      {editing ? (
        <FileEditorDialog
          serverId={server.id}
          path={editing.path}
          canWrite={canWrite}
          onClose={() => setEditing(null)}
          onSaved={invalidate}
        />
      ) : null}

      {ops.pendingDelete ? (
        <ConfirmDialog
          title={t("servers.files.deleteTitle")}
          message={t("servers.files.deleteConfirm")}
          busy={ops.remove.isPending}
          onConfirm={() => ops.remove.mutate(ops.pendingDelete!)}
          onClose={() => ops.setPendingDelete(null)}
        />
      ) : null}

      {ops.batchDelete ? (
        <ConfirmDialog
          title={t("servers.files.batchDeleteTitle")}
          message={t("servers.files.batchDeleteConfirm", { count: selectedCount })}
          busy={ops.batchRemove.isPending}
          onConfirm={() => ops.batchRemove.mutate()}
          onClose={() => ops.setBatchDelete(false)}
        />
      ) : null}
    </>
  );
}
