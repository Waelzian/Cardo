import { request } from './http';
import type { AccountSecurity, PasskeyInfo, PasskeyOptionsResponse, SessionInfo, TotpBegin } from './types';

export const accountApi = {
  security: () => request<AccountSecurity>('/api/account/security'),
  sessions: () => request<SessionInfo[]>('/api/account/sessions'),
  revokeSession: (sid: string) => request<void>(`/api/account/sessions/${sid}`, { method: 'DELETE' }),

  beginTotp: () => request<TotpBegin>('/api/account/mfa/totp/begin', { method: 'POST' }),
  confirmTotp: (code: string) =>
    request<{ message: string }>('/api/account/mfa/totp/confirm', {
      method: 'POST',
      body: JSON.stringify({ code }),
    }),
  removeTotp: () => request<void>('/api/account/mfa/totp', { method: 'DELETE' }),

  passkeys: () => request<PasskeyInfo[]>('/api/account/passkeys'),
  beginPasskey: (name: string | null) =>
    request<PasskeyOptionsResponse>('/api/account/passkeys/begin', {
      method: 'POST',
      body: JSON.stringify({ name }),
    }),
  completePasskey: (ceremonyId: string, attestation: unknown, name: string | null) =>
    request<PasskeyInfo>('/api/account/passkeys/complete', {
      method: 'POST',
      body: JSON.stringify({ ceremonyId, attestation, name }),
    }),
  renamePasskey: (id: string, name: string) =>
    request<PasskeyInfo>(`/api/account/passkeys/${id}`, {
      method: 'PUT',
      body: JSON.stringify({ name }),
    }),
  deletePasskey: (id: string) => request<void>(`/api/account/passkeys/${id}`, { method: 'DELETE' }),
};
