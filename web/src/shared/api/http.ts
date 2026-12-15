// 与 CardoDefaults.RequestedWithValue 一致；服务端只接受这个值。
const REQUESTED_WITH = "cardo-console";
const DEFAULT_TIMEOUT_MS = 20_000;

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
    readonly fieldErrors?: Record<string, string[]>,
    readonly details?: Record<string, unknown>,
    readonly traceId?: string,
    readonly reasonCode?: string,
    readonly remediation?: string,
  ) {
    super(message);
    this.name = "ApiError";
  }
}

export interface StepUpRequirement {
  error: "reauth_required" | "mfa_enrollment_required";
  required: "mfa" | "reauth" | null;
  windowSeconds: number | null;
}

type UnauthorizedHandler = (path: string) => void;
type StepUpHandler = (requirement: StepUpRequirement) => Promise<boolean>;

let onUnauthorized: UnauthorizedHandler | null = null;
let onStepUpRequired: StepUpHandler | null = null;

export function setUnauthorizedHandler(handler: UnauthorizedHandler | null) {
  onUnauthorized = handler;
}

export function setStepUpHandler(handler: StepUpHandler | null) {
  onStepUpRequired = handler;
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

interface ParsedErrorBody {
  code: string;
  message?: string;
  fields?: Record<string, string[]>;
  details?: Record<string, unknown>;
  traceId?: string;
  reasonCode?: string;
  remediation?: string;
  required: "mfa" | "reauth" | null;
  windowSeconds: number | null;
}

/**
 * 兼容三种包络：统一 `{ code, message, details, fieldErrors, traceId }`、
 * 旧服务器控制面 `{ error: { code, message, details, requestId } }` 与更早的
 * 扁平 `{ code, message, errors }`；字段级错误统一归入 `fields`。
 */
export function parseErrorBody(body: unknown, headerTraceId?: string | null): ParsedErrorBody {
  const payload = (body ?? {}) as Record<string, unknown>;
  const nested =
    payload.error && typeof payload.error === "object"
      ? (payload.error as {
          code?: unknown;
          message?: unknown;
          details?: unknown;
          traceId?: unknown;
          requestId?: unknown;
        })
      : null;

  const details =
    nested && nested.details && typeof nested.details === "object"
      ? (nested.details as Record<string, unknown>)
      : payload.details && typeof payload.details === "object"
        ? (payload.details as Record<string, unknown>)
        : null;

  const code =
    (typeof nested?.code === "string" && nested.code)
    || (typeof payload.error === "string" && payload.error)
    || (typeof payload.code === "string" && payload.code)
    || "request_failed";

  const message =
    (typeof nested?.message === "string" && nested.message)
    || (typeof payload.message === "string" && payload.message)
    || (typeof payload.detail === "string" && payload.detail)
    || (typeof payload.title === "string" && payload.title)
    || undefined;

  const fields =
    (payload.fieldErrors as Record<string, string[]> | undefined)
    || (details?.fieldErrors as Record<string, string[]> | undefined)
    || (details?.fields as Record<string, string[]> | undefined)
    || (payload.errors as Record<string, string[]> | undefined)
    || (details?.errors as Record<string, string[]> | undefined);

  const traceId =
    (typeof payload.traceId === "string" && payload.traceId)
    || (typeof nested?.traceId === "string" && nested.traceId)
    || (typeof payload.requestId === "string" && payload.requestId)
    || (typeof nested?.requestId === "string" && nested.requestId)
    || (typeof headerTraceId === "string" && headerTraceId)
    || undefined;

  const reasonCode = typeof details?.reasonCode === "string" ? details.reasonCode : undefined;
  const remediation = typeof details?.remediation === "string" ? details.remediation : undefined;

  const requiredValue = details?.required ?? payload.required;
  const required =
    requiredValue === "mfa" || requiredValue === "reauth" ? requiredValue : null;

  const windowValue = details?.windowSeconds ?? payload.windowSeconds;

  return {
    code,
    message,
    fields,
    details: details ?? undefined,
    traceId,
    reasonCode,
    remediation,
    required,
    windowSeconds: typeof windowValue === "number" ? windowValue : null,
  };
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

function fallbackMessage(code: string, status: number): string {
  switch (code) {
    case "unauthorized":
      return "需要登录。";
    case "forbidden":
      return "没有权限执行该操作。";
    case "reauth_required":
      return "需要重新验证后才能继续。";
    case "mfa_enrollment_required":
      return "需要先绑定验证器或通行密钥。";
    case "not_initialized":
      return "平台尚未初始化。";
    case "database_unavailable":
      return "数据库暂不可用。";
    default:
      return `请求失败（${status}）。`;
  }
}

export function fieldError(
  error: unknown,
  field: string,
): string | null {
  if (error instanceof ApiError) {
    return error.fieldErrors?.[field]?.[0] ?? null;
  }

  return null;
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.message;
  }

  return error instanceof Error ? error.message : "操作失败，请重试。";
}

export function queryString(values: Record<string, unknown>): string {
  const params = new URLSearchParams();

  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === "") {
      continue;
    }

    params.set(key, String(value));
  }

  const text = params.toString();
  return text ? `?${text}` : "";
}
