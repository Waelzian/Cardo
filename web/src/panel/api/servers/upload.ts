import { ApiError, parseErrorBody, requestStepUp } from "@/shared/api/http";
import type { ServerFileTransfer } from "@/shared/api/types";
import { REQUESTED_WITH } from "./shared";

function cancelledError(): ApiError {
  return new ApiError(0, "cancelled", "上传已取消。");
}

function checkAborted(signal?: AbortSignal): void {
  if (signal?.aborted) {
    throw cancelledError();
  }
}

/** 上传端点接原始文件流，需绕过 JSON 客户端以保留进度语义并避免 20s 超时。 */
export async function uploadFile(url: string, file: File, signal?: AbortSignal): Promise<ServerFileTransfer> {
  for (let attempt = 0; ; attempt += 1) {
    checkAborted(signal);
    const response = await sendUpload(url, file, signal);
    let text: string;
    try {
      text = await response.text();
    } catch {
      checkAborted(signal);
      throw new ApiError(0, "network_error", "无法连接服务器，请检查网络。");
    }
    let body: Record<string, unknown> | null = null;
    if (text) {
      try {
        body = JSON.parse(text) as Record<string, unknown>;
      } catch {
        body = null;
      }
    }

    if (response.ok) {
      return body as unknown as ServerFileTransfer;
    }

    // 覆盖上传要求二次验证：完成 step-up 后重试一次原始请求。
    if (response.status === 403 && attempt === 0) {
      const parsed = parseErrorBody(body);
      const verified = await requestStepUp({
        error: parsed.code,
        required: parsed.required ?? undefined,
        windowSeconds: parsed.windowSeconds ?? undefined,
      });

      if (verified) {
        continue;
      }
    }

    const parsed = parseErrorBody(body);
    const message = parsed.message ?? `上传失败（${response.status}）。`;
    throw new ApiError(response.status, parsed.code, message, parsed.fields);
  }
}

/** 带进度的上传版本；XHR 是浏览器提供上传进度的唯一通道。 */
export async function uploadFileWithProgress(
  url: string,
  file: File,
  onProgress: (ratio: number) => void,
  signal?: AbortSignal,
): Promise<ServerFileTransfer> {
  for (let attempt = 0; ; attempt += 1) {
    checkAborted(signal);
    const outcome = await sendUploadWithProgress(url, file, onProgress, signal);

    if (outcome.status >= 200 && outcome.status < 300) {
      return outcome.body as unknown as ServerFileTransfer;
    }

    if (outcome.status === 403 && attempt === 0) {
      const parsed = parseErrorBody(outcome.body);
      const verified = await requestStepUp({
        error: parsed.code,
        required: parsed.required ?? undefined,
        windowSeconds: parsed.windowSeconds ?? undefined,
      });

      if (verified) {
        continue;
      }
    }

    const parsed = parseErrorBody(outcome.body);
    throw new ApiError(
      outcome.status,
      parsed.code,
      parsed.message ?? `上传失败（${outcome.status}）。`,
      parsed.fields,
    );
  }
}

function sendUploadWithProgress(
  url: string,
  file: File,
  onProgress: (ratio: number) => void,
  signal?: AbortSignal,
): Promise<{ status: number; body: Record<string, unknown> | null }> {
  return new Promise((resolve, reject) => {
    if (signal?.aborted) {
      reject(cancelledError());
      return;
    }

    const xhr = new XMLHttpRequest();
    let settled = false;

    const onAbort = () => {
      try {
        xhr.abort();
      } catch {
        // 请求已结束。
      }
    };
    const cleanup = () => {
      signal?.removeEventListener("abort", onAbort);
    };
    const settle = () => {
      if (settled) {
        return false;
      }
      settled = true;
      cleanup();
      return true;
    };

    xhr.open("POST", url);
    xhr.withCredentials = true;
    xhr.setRequestHeader("X-Requested-With", REQUESTED_WITH);
    xhr.setRequestHeader("Content-Type", "application/octet-stream");

    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable && event.total > 0) {
        onProgress(Math.min(1, event.loaded / event.total));
      }
    };

    xhr.onload = () => {
      if (!settle()) {
        return;
      }
      let body: Record<string, unknown> | null = null;
      if (xhr.responseText) {
        try {
          body = JSON.parse(xhr.responseText) as Record<string, unknown>;
        } catch {
          body = null;
        }
      }

      resolve({ status: xhr.status, body });
    };

    xhr.onerror = () => {
      if (!settle()) {
        return;
      }
      reject(new ApiError(0, "network_error", "无法连接服务器，请检查网络。"));
    };

    xhr.onabort = () => {
      if (!settle()) {
        return;
      }
      reject(cancelledError());
    };

    signal?.addEventListener("abort", onAbort, { once: true });
    xhr.send(file);
  });
}

async function sendUpload(url: string, file: File, signal?: AbortSignal): Promise<Response> {
  try {
    return await fetch(url, {
      method: "POST",
      credentials: "same-origin",
      headers: {
        "X-Requested-With": REQUESTED_WITH,
        "Content-Type": "application/octet-stream",
      },
      body: file,
      signal,
    });
  } catch {
    if (signal?.aborted) {
      throw cancelledError();
    }
    throw new ApiError(0, "network_error", "无法连接服务器，请检查网络。");
  }
}
