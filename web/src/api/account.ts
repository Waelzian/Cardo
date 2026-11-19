import { request } from './http';
import type {
  AccountProfile,
  AccountSecurity,
  AuthorizedClient,
  ChangePasswordResult,
  PasskeyInfo,
  PasskeyOptionsResponse,
  SessionInfo,
  StepUpMethods,
  StepUpRequest,
  StepUpResult,
  TotpBegin,
} from './types';

export const accountApi = {
  security: () => request<AccountSecurity>('/api/account/security'),
  sessions: () => request<SessionInfo[]>('/api/account/sessions'),
  revokeSession: (sid: string) => request<void>(`/api/account/sessions/${sid}`, { method: 'DELETE' }),

  stepUpMethods: () => request<StepUpMethods>('/api/account/step-up/methods'),
  beginStepUpPasskey: () =>
    request<PasskeyOptionsResponse>('/api/account/step-up/passkey/begin', { method: 'POST' }),
  stepUp: (payload: StepUpRequest) =>
    request<StepUpResult>('/api/account/step-up', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  profile: () => request<AccountProfile>('/api/account/profile'),
  updateProfile: (displayName: string) =>
    request<AccountProfile>('/api/account/profile', {
      method: 'PUT',
      body: JSON.stringify({ displayName }),
    }),
  changePassword: (currentPassword: string, newPassword: string) =>
    request<ChangePasswordResult>('/api/account/password', {
      method: 'POST',
      body: JSON.stringify({ currentPassword, newPassword }),
    }),
  requestEmailChange: (email: string) =>
    request<{ email: string }>('/api/account/email/change', {
      method: 'POST',
      body: JSON.stringify({ email }),
    }),
  verifyEmailChange: (token: string) =>
    request<{ message: string }>('/api/account/email/verify', {
      method: 'POST',
      body: JSON.stringify({ token }),
    }),

  authorizations: () => request<AuthorizedClient[]>('/api/account/authorizations'),
  revokeAuthorization: (id: string) =>
    request<void>(`/api/account/authorizations/${id}`, { method: 'DELETE' }),
  revokeOfflineAccess: (id: string, resource?: string | null) =>
    request<void>(
      `/api/account/authorizations/${id}/offline-access${
        resource ? `?resource=${encodeURIComponent(resource)}` : ''
      }`,
      { method: 'DELETE' },
    ),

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
