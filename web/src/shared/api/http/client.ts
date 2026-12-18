import { ApiError, fallbackMessage, parseErrorBody } from "./errors";

// 与 CardoDefaults.RequestedWithValue 一致；服务端只接受这个值。
const REQUESTED_WITH = "cardo-console";
const DEFAULT_TIMEOUT_MS = 20_000;

export interface StepUpRequirement {
  error: "reauth_required" | "mfa_enrollment_required";
  required: "mfa" | "reauth" | null;
  windowSeconds: number | null;
}

type UnauthorizedHandler = (path: string) => void;
type StepUpHandler = (requirement: StepUpRequirement) => Promise<boolean>;
type ForbiddenHandler = () => void;
type EnvironmentHeaderProvider = () => string | null;

let onUnauthorized: UnauthorizedHandler | null = null;
let onStepUpRequired: StepUpHandler | null = null;
let onForbidden: ForbiddenHandler | null = null;
let getEnvironmentHeader: EnvironmentHeaderProvider | null = null;

export function setUnauthorizedHandler(handler: UnauthorizedHandler | null) {
  onUnauthorized = handler;
}

export function setStepUpHandler(handler: StepUpHandler | null) {
  onStepUpRequired = handler;
}

export function setForbiddenHandler(handler: ForbiddenHandler | null) {
  onForbidden = handler;
}

export function setEnvironmentHeaderProvider(provider: EnvironmentHeaderProvider | null) {
  getEnvironmentHeader = provider;
}

/** 供绕过 request() 的流式端点（如文件上传）复用二次验证流程。 */
export async function requestStepUp(payload: {
  error?: string;
  required?: string;
  windowSeconds?: number;
}): Promise<boolean> {
  if (!onStepUpRequired) {
    return false;
  }

  const code = payload.error;
  if (code !== "reauth_required" && code !== "mfa_enrollment_required") {
    return false;
  }

  return onStepUpRequired({
    error: code,
    required:
      payload.required === "mfa" || payload.required === "reauth"
        ? payload.required
        : null,
    windowSeconds:
      typeof payload.windowSeconds === "number" ? payload.windowSeconds : null,
  });
}

export interface RequestOptions {
  /** Sensitive endpoints retry once after a successful step-up. */
  allowStepUp?: boolean;
  /** Login and MFA endpoints must surface 401 without forcing a redirect. */
  allowAuthRedirect?: boolean;
  /** Override the default 20s timeout (large uploads). */
  timeoutMs?: number;
}

export async function request<T>(
  path: string,
  init: RequestInit = {},
  options: RequestOptions = {},
): Promise<T> {
  const { allowStepUp = true, allowAuthRedirect = true } = options;
  const response = await send(path, init, options.timeoutMs);
  const body = await parseBody(response);

  if (response.ok) {
    return body as T;
  }

  const parsed = parseErrorBody(body, response.headers.get("X-Request-Id"));

  const code = parsed.code;

  if (response.status === 401 && allowAuthRedirect) {
    onUnauthorized?.(path);
  }

  if (response.status === 403) {
    onForbidden?.();
  }

  if (
    allowStepUp
    && response.status === 403
    && onStepUpRequired
    && (code === "reauth_required" || code === "mfa_enrollment_required")
  ) {
    const verified = await onStepUpRequired({
      error: code,
      required: parsed.required,
      windowSeconds: parsed.windowSeconds,
    });

    if (verified) {
      return request<T>(path, init, { ...options, allowStepUp: false });
    }
  }

  throw new ApiError(
    response.status,
    code,
    parsed.message ?? fallbackMessage(code, response.status),
    parsed.fields,
    parsed.details,
    parsed.traceId,
    parsed.reasonCode,
    parsed.remediation,
  );
}

/** 下载类端点：成功时返回原始文本（JSON/YAML），失败按普通 API 错误处理。 */
export async function requestText(
  path: string,
  init: RequestInit = {},
): Promise<string> {
  const response = await send(path, init);

  if (response.ok) {
    return response.text();
  }

  const parsed = parseErrorBody(await parseBody(response), response.headers.get("X-Request-Id"));

  throw new ApiError(
    response.status,
    parsed.code,
    parsed.message ?? fallbackMessage(parsed.code, response.status),
    parsed.fields,
    parsed.details,
    parsed.traceId,
    parsed.reasonCode,
    parsed.remediation,
  );
}

async function send(path: string, init: RequestInit, timeoutMs = DEFAULT_TIMEOUT_MS): Promise<Response> {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), timeoutMs);
  const outer = init.signal;

  if (outer) {
    if (outer.aborted) {
      controller.abort();
    } else {
      outer.addEventListener("abort", () => controller.abort(), { once: true });
    }
  }

  const headers = new Headers(init.headers);
  headers.set("X-Requested-With", REQUESTED_WITH);
  const environmentId = getEnvironmentHeader?.();
  if (environmentId && !headers.has("X-Cardo-Environment")) {
    headers.set("X-Cardo-Environment", environmentId);
  }

  if (
    init.body !== undefined
    && !(init.body instanceof FormData)
    && !headers.has("Content-Type")
  ) {
    headers.set("Content-Type", "application/json");
  }

  try {
    return await fetch(path, {
      credentials: "same-origin",
      ...init,
      headers,
      signal: controller.signal,
    });
  } catch (error) {
    if (error instanceof DOMException && error.name === "AbortError") {
      throw new ApiError(0, "timeout", "请求超时，请重试。");
    }

    throw new ApiError(0, "network_error", "无法连接服务器，请检查网络。");
  } finally {
    clearTimeout(timeout);
  }
}

async function parseBody(response: Response): Promise<unknown> {
  if (response.status === 204) {
    return null;
  }

  const text = await response.text();
  if (!text) {
    return null;
  }

  try {
    return JSON.parse(text);
  } catch {
    return null;
  }
}
