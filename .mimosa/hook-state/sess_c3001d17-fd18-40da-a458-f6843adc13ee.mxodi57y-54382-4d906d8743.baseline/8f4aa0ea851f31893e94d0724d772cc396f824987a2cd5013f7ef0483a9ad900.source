import { useMutation } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { ApiError, errorMessage, serversApi } from "@/panel/api";
import type { ServerFileEntry, ServerFileTransfer } from "@/shared/api/types";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { joinPath } from "./pathUtils";

export type FilePrompt =
  | { kind: "mkdir" }
  | { kind: "rename"; entry: ServerFileEntry }
  | { kind: "move" }
  | { kind: "extract"; entry: ServerFileEntry };

export type ChmodTarget = { paths: string[]; label: string } | null;

/** 文件页签的全部写操作与对话框状态；页面只负责布局与选择。 */
export function useFileOperations(
  serverId: string,
  path: string,
  selectedPaths: string[],
  invalidate: () => void,
) {
  const { t } = useI18n();
  const { notify } = useToast();
  const lastFileRef = useRef<File | null>(null);
  const [uploadResult, setUploadResult] = useState<ServerFileTransfer | null>(null);
  const [pendingOverwrite, setPendingOverwrite] = useState<File | null>(null);
  const [pendingDelete, setPendingDelete] = useState<ServerFileEntry | null>(null);
  const [batchDelete, setBatchDelete] = useState(false);
  const [chmodTarget, setChmodTarget] = useState<ChmodTarget>(null);
  const [compressPaths, setCompressPaths] = useState<string[] | null>(null);

  const upload = useMutation({
    mutationFn: (input: { file: File; overwrite: boolean }) =>
      serversApi.files.upload(serverId, joinPath(path, input.file.name), input.file, input.overwrite),
    onSuccess: (result) => {
      setUploadResult(result);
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

  const promptOp = useMutation({
    mutationFn: (input: { prompt: FilePrompt; value: string }) => {
      switch (input.prompt.kind) {
        case "mkdir":
          return serversApi.files.mkdir(serverId, joinPath(path, input.value));
        case "rename":
          return serversApi.files.rename(serverId, input.prompt.entry.path, joinPath(path, input.value));
        case "move":
          return serversApi.files.batchMove(serverId, selectedPaths, input.value);
        default:
          return serversApi.files.extract(serverId, input.prompt.entry.path, input.value, null);
      }
    },
    onSuccess: (_result, input) => {
      notify("success", t(
        input.prompt.kind === "mkdir" ? "servers.files.created"
          : input.prompt.kind === "rename" ? "servers.files.renamed"
            : input.prompt.kind === "move" ? "servers.files.moved"
              : "servers.files.extracted",
      ));
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const remove = useMutation({
    mutationFn: (entry: ServerFileEntry) =>
      serversApi.files.remove(serverId, entry.path, entry.isDirectory),
    onSuccess: () => {
      notify("success", t("servers.files.deleted"));
      setPendingDelete(null);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const batchRemove = useMutation({
    mutationFn: () => serversApi.files.batchDelete(serverId, selectedPaths, true),
    onSuccess: () => {
      notify("success", t("servers.files.batchDeleted"));
      setBatchDelete(false);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const chmod = useMutation({
    mutationFn: (input: { mode: number; recursive: boolean }) =>
      serversApi.files.chmod(serverId, chmodTarget?.paths ?? [], input.mode, input.recursive),
    onSuccess: () => {
      notify("success", t("servers.files.chmodDone"));
      setChmodTarget(null);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const compress = useMutation({
    mutationFn: (input: { destination: string; format: string }) =>
      serversApi.files.compress(serverId, compressPaths ?? [], input.destination, input.format),
    onSuccess: () => {
      notify("success", t("servers.files.compressDone"));
      setCompressPaths(null);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  return {
    lastFileRef,
    uploadResult,
    upload,
    promptOp,
    remove,
    batchRemove,
    chmod,
    compress,
    pendingOverwrite,
    setPendingOverwrite,
    pendingDelete,
    setPendingDelete,
    batchDelete,
    setBatchDelete,
    chmodTarget,
    setChmodTarget,
    compressPaths,
    setCompressPaths,
  };
}
