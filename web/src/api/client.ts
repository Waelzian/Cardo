import type {
  CompleteSetupRequest,
  PlatformInfo,
  PlatformSettings,
  SessionUser,
  SetupStatus,
  SmtpSettingsInput,
  TestDatabaseResult,
  TestEmailResult,
  UpdatePlatformSettingsRequest,
} from './types';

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

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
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
    const payload = body as { code?: string; message?: string; title?: string; errors?: Record<string, string[]> } | null;
    throw new ApiError(
      response.status,
      payload?.code ?? 'request_failed',
      payload?.message ?? payload?.title ?? `请求失败（${response.status}）`,
      payload?.errors,
    );
  }

  return body as T;
}

export const api = {
  setupStatus: () => request<SetupStatus>('/api/setup/status'),
  testDatabase: () => request<TestDatabaseResult>('/api/setup/test-database', { method: 'POST' }),
  testSetupEmail: (smtp: SmtpSettingsInput, to: string) =>
    request<TestEmailResult>('/api/setup/test-email', {
      method: 'POST',
      body: JSON.stringify({ smtp, to }),
    }),
  completeSetup: (payload: CompleteSetupRequest) =>
    request<{ userId: string; userName: string; displayName: string }>('/api/setup/complete', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  login: (userName: string, password: string) =>
    request<SessionUser>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ userName, password }),
    }),
  logout: () => request<void>('/api/auth/logout', { method: 'POST' }),
  me: () => request<SessionUser>('/api/auth/me'),

  platformInfo: () => request<PlatformInfo>('/api/platform/info'),
  platformSettings: () => request<PlatformSettings>('/api/platform/settings'),
  updateSettings: (payload: UpdatePlatformSettingsRequest) =>
    request<PlatformSettings>('/api/platform/settings', {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),
  testEmail: (to: string) =>
    request<TestEmailResult>('/api/platform/email/test', {
      method: 'POST',
      body: JSON.stringify({ to }),
    }),
};
