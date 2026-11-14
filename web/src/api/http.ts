const REQUESTED_WITH = 'mc609-console';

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

export async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const response = await fetch(path, {
    credentials: 'same-origin',
    ...init,
    headers: {
      'Content-Type': 'application/json',
      'X-Requested-With': REQUESTED_WITH,
      ...(init.headers ?? {}),
    },
  });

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
      | { code?: string; message?: string; title?: string; errors?: Record<string, string[]> }
      | null;

    throw new ApiError(
      response.status,
      payload?.code ?? 'request_failed',
      payload?.message ?? payload?.title ?? `请求失败（${response.status}）`,
      payload?.errors,
    );
  }

  return body as T;
}
