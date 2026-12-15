import { request, type RequestOptions } from "./http";
import type {
  AccountProfile,
  AccountSecurity,
  AccountSessionInfo,
  AuthorizedClient,
  ChangePasswordResult,
  PasskeyCreateResult,
  PasskeyInfo,
  PasskeyOptionsResponse,
  RecoveryCodesResult,
  RecoveryCodesStatus,
  StepUpMethods,
  StepUpRequest,
  StepUpResult,
  StepUpReturnOrigins,
  TotpBegin,
  TotpConfirmResult,
} from "./types";

export const accountApi = {
  profile: () => request<AccountProfile>("/api/account/profile"),

  updateProfile: (displayName: string) =>
    request<AccountProfile>("/api/account/profile", {
      method: "PUT",
      body: JSON.stringify({ displayName }),
    }),

  changePassword: (currentPassword: string, newPassword: string) =>
    request<ChangePasswordResult>("/api/account/password", {
      method: "POST",
      body: JSON.stringify({ currentPassword, newPassword }),
    }),

  requestEmailChange: (email: string) =>
    request<{ email: string }>("/api/account/email/change", {
      method: "POST",
      body: JSON.stringify({ email }),
    }),

  verifyEmailChange: (token: string) =>
    request<{ message: string }>(
      "/api/account/email/verify",
      { method: "POST", body: JSON.stringify({ token }) },
      { allowAuthRedirect: false },
    ),

  security: () => request<AccountSecurity>("/api/account/security"),

  sessions: () => request<AccountSessionInfo[]>("/api/account/sessions"),

  revokeSession: (sid: string) =>
    request<void>(`/api/account/sessions/${sid}`, { method: "DELETE" }),

  stepUpMethods: () => request<StepUpMethods>("/api/account/step-up/methods"),

  stepUpReturnOrigins: () =>
    request<StepUpReturnOrigins>("/api/account/step-up/return-origins"),

  beginStepUpPasskey: () =>
    request<PasskeyOptionsResponse>("/api/account/step-up/passkey/begin", { method: "POST" }),

  stepUp: (payload: StepUpRequest) =>
    request<StepUpResult>("/api/account/step-up", {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  beginTotp: () => request<TotpBegin>("/api/account/mfa/totp/begin", { method: "POST" }),

  confirmTotp: (code: string, options: RequestOptions = {}) =>
    request<TotpConfirmResult>(
      "/api/account/mfa/totp/confirm",
      {
        method: "POST",
        body: JSON.stringify({ code }),
      },
      options,
    ),

  removeTotp: () => request<void>("/api/account/mfa/totp", { method: "DELETE" }),

  recoveryCodes: () =>
    request<RecoveryCodesStatus>("/api/account/mfa/recovery-codes"),

  regenerateRecoveryCodes: () =>
    request<RecoveryCodesResult>("/api/account/mfa/recovery-codes/regenerate", {
      method: "POST",
    }),

  passkeys: () => request<PasskeyInfo[]>("/api/account/passkeys"),

  beginPasskey: (name: string | null) =>
    request<PasskeyOptionsResponse>("/api/account/passkeys/begin", {
      method: "POST",
      body: JSON.stringify({ name }),
    }),

  completePasskey: (ceremonyId: string, attestation: unknown, name: string | null) =>
    request<PasskeyCreateResult>("/api/account/passkeys/complete", {
      method: "POST",
      body: JSON.stringify({ ceremonyId, attestation, name }),
    }),

  renamePasskey: (id: string, name: string) =>
    request<PasskeyInfo>(`/api/account/passkeys/${id}`, {
      method: "PUT",
      body: JSON.stringify({ name }),
    }),

  deletePasskey: (id: string) =>
    request<void>(`/api/account/passkeys/${id}`, { method: "DELETE" }),

  authorizations: () => request<AuthorizedClient[]>("/api/account/authorizations"),

  revokeAuthorization: (clientId: string) =>
    request<void>(`/api/account/authorizations/${clientId}`, { method: "DELETE" }),

  revokeOfflineAccess: (clientId: string, resource?: string | null) =>
    request<void>(
      `/api/account/authorizations/${clientId}/offline-access${
        resource ? `?resource=${encodeURIComponent(resource)}` : ""
      }`,
      { method: "DELETE" },
    ),
};
