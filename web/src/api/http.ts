const REQUESTED_WITH = 'mc609-console';
const DEFAULT_TIMEOUT_MS = 15_000;

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
    readonly fieldErrors?: Record<string, string[]>,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

/** 会话过期时的统一出口；由 App 注册，非认证流程页的 401 都走这里回登录页。 */
let onUnauthorized: ((path: string) => void) | null = null;

export function setUnauthorizedHandler(handler: ((path: string) => void) | null) {
  onUnauthorized = handler;
}

export interface StepUpRequirement {
  error: 'reauth_required' | 'mfa_enrollment_required';
  required: 'mfa' | 'reauth';
  windowSeconds: number;
}

/** 敏感操作 403 的统一出口；由 StepUpGate 注册，返回 true 表示补验成功、可以重试原请求。 */
let onStepUpRequired: ((requirement: StepUpRequirement) => Promise<boolean>) | null = null;

export function setStepUpHandler(
  handler: ((requirement: StepUpRequirement) => Promise<boolean>) | null,
) {
  onStepUpRequired = handler;
}

export async function request<T>(
  path: string,
  init: RequestInit = {},
  allowStepUp = true,
): Promise<T> {
  let response: Response;

  try {
    response = await fetch(path, {
      credentials: 'same-origin',
      ...init,
      signal: withTimeout(init.signal),
      headers: {
        'Content-Type': 'application/json',
        'X-Requested-With': REQUESTED_WITH,
        ...(init.headers ?? {}),
      },
    });
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw new ApiError(0, 'timeout', '请求超时。');
    }

    throw error;
  }

  const text = await response.text();
  let body: unknown = null;

  if (text) {
    try {
      body = JSON.parse(text);
    } catch {
      body = null;
    }
  }

  if (!response.ok) {
    const payload = body as
      | {
          code?: string;
          message?: string;
          title?: string;
          errors?: Record<string, string[]>;
          error?: string;
          required?: string;
          window_seconds?: number;
        }
      | null;

    if (response.status === 401) {
      onUnauthorized?.(path);
    }

    // 敏感操作：先补验再自动重试一次。控制台统一拦截，页面代码无需感知。
    if (
      allowStepUp &&
      response.status === 403 &&
      onStepUpRequired &&
      (payload?.error === 'reauth_required' || payload?.error === 'mfa_enrollment_required')
    ) {
      const verified = await onStepUpRequired({
        error: payload.error,
        required: payload.required === 'mfa' ? 'mfa' : 'reauth',
        windowSeconds: payload.window_seconds ?? 900,
      });

      if (verified) {
        return request<T>(path, init, false);
      }
    }

    const message =
      payload?.message
      ?? payload?.title
      ?? (payload?.error === 'reauth_required'
        ? '需要重新验证后才能继续。'
        : payload?.error === 'mfa_enrollment_required'
          ? '需要先绑定验证器或通行密钥。'
          : `请求失败（${response.status}）`);

    throw new ApiError(
      response.status,
      payload?.code ?? payload?.error ?? 'request_failed',
      message,
      payload?.errors,
    );
  }

  return body as T;
}

/** 合并调用方传入的 signal 与默认超时；超时或外部中止都走 AbortError。 */
function withTimeout(outer: AbortSignal | null | undefined): AbortSignal {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), DEFAULT_TIMEOUT_MS);

  const finish = () => {
    clearTimeout(timer);
  };

  if (outer) {
    if (outer.aborted) {
      controller.abort();
      clearTimeout(timer);
      return controller.signal;
    }

    outer.addEventListener('abort', () => controller.abort(), { once: true });
    controller.signal.addEventListener('abort', finish, { once: true });
    return controller.signal;
  }

  controller.signal.addEventListener('abort', finish, { once: true });
  return controller.signal;
}
