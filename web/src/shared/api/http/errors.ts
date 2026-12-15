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

export function fallbackMessage(code: string, status: number): string {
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
