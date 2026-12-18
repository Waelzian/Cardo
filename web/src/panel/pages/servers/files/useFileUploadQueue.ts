import { useEffect, useRef, useState } from "react";
import { serversApi } from "@/panel/api";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { directoriesOf, type UploadItem } from "./uploadTree";
import { joinPath } from "./pathUtils";

type Progress = { name: string; ratio: number; index: number; total: number };
export type UploadResult = { failed: number; errors: string[]; cancelled: boolean };

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

/**
 * 批量/文件夹上传：先按相对路径创建目录，再逐个上传并回报进度。
 * 同名文件报 file_exists 时计入失败，不静默覆盖。
 */
export function useFileUploadQueue(serverId: string, path: string) {
  const { t } = useI18n();
  const [busy, setBusy] = useState(false);
  const [progress, setProgress] = useState<Progress | null>(null);
  const busyRef = useRef(false);
  const controllerRef = useRef<AbortController | null>(null);
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      controllerRef.current?.abort();
      controllerRef.current = null;
    };
  }, []);

  async function upload(items: UploadItem[]): Promise<UploadResult> {
    if (items.length === 0) {
      return { failed: 0, errors: [], cancelled: false };
    }
    if (busyRef.current) {
      return { failed: items.length, errors: [t("servers.files.uploadInProgress")], cancelled: false };
    }

    busyRef.current = true;
    const controller = new AbortController();
    controllerRef.current = controller;
    setBusy(true);
    const errors: string[] = [];
    let cancelled = false;

    try {
      for (const directory of directoriesOf(items)) {
        if (controller.signal.aborted) {
          cancelled = true;
          break;
        }
        try {
          await serversApi.files.mkdir(serverId, joinPath(path, directory));
        } catch (error) {
          if (controller.signal.aborted) {
            cancelled = true;
            break;
          }
          errors.push(`${directory}: ${messageOf(error)}`);
        }
      }

      if (!cancelled) {
        let index = 0;
        for (const item of items) {
          if (controller.signal.aborted) {
            cancelled = true;
            break;
          }
          index += 1;
          if (mountedRef.current) {
            setProgress({ name: item.relative, ratio: 0, index, total: items.length });
          }
          try {
            await serversApi.files.uploadWithProgress(
              serverId,
              joinPath(path, item.relative),
              item.file,
              false,
              (ratio) => {
                if (mountedRef.current) {
                  setProgress({ name: item.relative, ratio, index, total: items.length });
                }
              },
              controller.signal,
            );
          } catch (error) {
            if (controller.signal.aborted) {
              cancelled = true;
              break;
            }
            errors.push(`${item.relative}: ${messageOf(error)}`);
          }
        }
      }
    } finally {
      if (controllerRef.current === controller) {
        controllerRef.current = null;
      }
      busyRef.current = false;
      if (mountedRef.current) {
        setBusy(false);
        setProgress(null);
      }
    }

    return { failed: errors.length, errors, cancelled };
  }

  function cancel(): void {
    controllerRef.current?.abort();
  }

  return { busy, progress, upload, cancel };
}
