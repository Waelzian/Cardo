import { request } from './http';
import type {
  AccountSessionResponse,
  AccountsResponse,
  InvitationPreview,
  LoginResponse,
  PasskeyOptionsResponse,
  PublicSecurityPolicy,
  RegisterRequest,
  RegistrationStatus,
  SessionUser,
  TotpBegin,
} from './types';

export const authApi = {
  login: (userName: string, password: string) =>
    request<LoginResponse>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ userName, password }),
    }),
  logout: () => request<AccountSessionResponse>('/api/auth/logout', { method: 'POST' }),
  me: () => request<SessionUser>('/api/auth/me'),

  accounts: () => request<AccountsResponse>('/api/auth/accounts'),
  activateAccount: (userId: string) =>
    request<{ user: SessionUser }>(`/api/auth/accounts/${userId}/activate`, { method: 'POST' }),
  removeAccount: (userId: string) =>
    request<AccountSessionResponse>(`/api/auth/accounts/${userId}`, { method: 'DELETE' }),

  verifyTotp: (challengeId: string, code: string) =>
    request<LoginResponse>('/api/auth/mfa/totp/verify', {
      method: 'POST',
      body: JSON.stringify({ challengeId, code }),
    }),
  beginLoginTotpEnrollment: (challengeId: string) =>
    request<TotpBegin & { challengeId: string }>('/api/auth/mfa/enroll/totp/begin', {
      method: 'POST',
      body: JSON.stringify({ challengeId }),
    }),
  completeLoginTotpEnrollment: (challengeId: string, code: string) =>
    request<LoginResponse>('/api/auth/mfa/enroll/totp/complete', {
      method: 'POST',
      body: JSON.stringify({ challengeId, code }),
    }),

  passkeyLoginBegin: (userName: string | null) =>
    request<PasskeyOptionsResponse>('/api/auth/passkey/begin', {
      method: 'POST',
      body: JSON.stringify({ userName }),
    }),
  passkeyLoginComplete: (ceremonyId: string, assertion: unknown) =>
    request<LoginResponse>('/api/auth/passkey/complete', {
      method: 'POST',
      body: JSON.stringify({ ceremonyId, assertion }),
    }),

  invitationPreview: (token: string) => request<InvitationPreview>(`/api/auth/invitations/${token}`),
  acceptInvitation: (token: string, password: string) =>
    request<{ userName: string }>(`/api/auth/invitations/${token}/accept`, {
      method: 'POST',
      body: JSON.stringify({ password }),
    }),

  registrationStatus: () => request<RegistrationStatus>('/api/auth/registration'),
  register: (payload: RegisterRequest) =>
    request<{ userName: string; status: string }>('/api/auth/register', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  verifyEmail: (token: string) =>
    request<{ message: string }>('/api/auth/verify-email', {
      method: 'POST',
      body: JSON.stringify({ token }),
    }),
  resendVerification: (userName: string) =>
    request<{ message: string }>('/api/auth/verify-email/resend', {
      method: 'POST',
      body: JSON.stringify({ userName }),
    }),

  publicSecurityPolicy: () => request<PublicSecurityPolicy>('/api/public/security-policy'),
};
