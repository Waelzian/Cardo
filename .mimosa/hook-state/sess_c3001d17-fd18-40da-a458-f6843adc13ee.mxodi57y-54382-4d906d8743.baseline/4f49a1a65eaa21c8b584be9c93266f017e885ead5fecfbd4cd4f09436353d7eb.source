import { useState } from "react";
import { serversApi } from "@/panel/api";
import { directoriesOf, type UploadItem } from "./uploadTree";
import { joinPath } from "./pathUtils";

type Progress = { name: string; ratio: number; index: number; total: number };

/**
 * 批量/文件夹上传：先按相对路径创建目录，再逐个上传并回报进度。
 * 同名文件报 file_exists 时计入失败，不静默覆盖。
 */
export function useFileUploadQueue(serverId: string, path: string) {
  const [busy, setBusy] = useState(false);
  const [progress, setProgress] = useState<Progress | null>(null);

  async function upload(items: UploadItem[]): Promise<{ failed: number; errors: string[] }> {
    if (items.length === 0) {
      return { failed: 0, errors: [] };
    }

    setBusy(true);
    const errors: string[] = [];

    try {
      for (const directory of directoriesOf(items)) {
        try {
          await serversApi.files.mkdir(serverId, joinPath(path, directory));
        } catch {
          // 目录已存在（os.Root 的 MkdirAll 幂等）；其余错误在上传阶段会暴露。
        }
      }

      let index = 0;
      for (const item of items) {
        index += 1;
        setProgress({ name: item.relative, ratio: 0, index, total: items.length });

        try {
          await serversApi.files.uploadWithProgress(
            serverId,
            joinPath(path, item.relative),
            item.file,
            false,
            (ratio) => setProgress({ name: item.relative, ratio, index, total: items.length }),
          );
        } catch (error) {
          errors.push(`${item.relative}: ${error instanceof Error ? error.message : String(error)}`);
        }
      }
    } finally {
      setBusy(false);
      setProgress(null);
    }

    return { failed: errors.length, errors };
  }

  return { busy, progress, upload };
}
