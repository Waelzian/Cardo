import { request } from "@/shared/api/http";
import type {
  AccountActivationResponse,
  AccountSessionResponse,
  AccountsResponse,
  InvitationPreview,
  LoginResponse,
  LogoutResponse,
  PasskeyOptionsResponse,
  PublicSecurityPolicy,
  RegisterRequest,
  RegisterResponse,
  RegistrationStatus,
  SessionUser,
  TotpEnrollBegin,
} from "@/shared/api/types";

export const authApi = {
  me: () =>
    request<SessionUser>("/api/auth/me", {}, { allowAuthRedirect: false, allowStepUp: false }),

  login: (userName: string, password: string) =>
    request<LoginResponse>(
      "/api/auth/login",
      { method: "POST", body: JSON.stringify({ userName, password }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  logout: () => request<LogoutResponse>("/api/auth/logout", { method: "POST" }),

  accounts: () => request<AccountsResponse>("/api/auth/accounts"),

  activateAccount: (userId: string) =>
    request<AccountActivationResponse>(
      `/api/auth/accounts/${userId}/activate`,
      { method: "POST" },
      // Platform admins must sign in again; a step-up cannot substitute.
      { allowStepUp: false },
    ),

  removeAccount: (userId: string) =>
    request<AccountSessionResponse>(`/api/auth/accounts/${userId}`, { method: "DELETE" }),

  verifyTotp: (challengeId: string, code: string) =>
    request<LoginResponse>(
      "/api/auth/mfa/totp/verify",
      { method: "POST", body: JSON.stringify({ challengeId, code }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  verifyRecovery: (challengeId: string, code: string) =>
    request<LoginResponse>(
      "/api/auth/mfa/recovery/verify",
      { method: "POST", body: JSON.stringify({ challengeId, code }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  mfaPasskeyBegin: (challengeId: string) =>
    request<PasskeyOptionsResponse>(
      "/api/auth/mfa/passkey/begin",
      { method: "POST", body: JSON.stringify({ challengeId }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  mfaPasskeyComplete: (challengeId: string, ceremonyId: string, assertion: unknown) =>
    request<LoginResponse>(
      "/api/auth/mfa/passkey/complete",
      { method: "POST", body: JSON.stringify({ challengeId, ceremonyId, assertion }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  beginLoginTotpEnrollment: (challengeId: string) =>
    request<TotpEnrollBegin>(
      "/api/auth/mfa/enroll/totp/begin",
      { method: "POST", body: JSON.stringify({ challengeId }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  completeLoginTotpEnrollment: (challengeId: string, code: string) =>
    request<LoginResponse>(
      "/api/auth/mfa/enroll/totp/complete",
      { method: "POST", body: JSON.stringify({ challengeId, code }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  beginLoginPasskeyEnrollment: (challengeId: string, name: string | null) =>
    request<PasskeyOptionsResponse>(
      "/api/auth/mfa/enroll/passkey/begin",
      { method: "POST", body: JSON.stringify({ challengeId, name }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  completeLoginPasskeyEnrollment: (
    challengeId: string,
    ceremonyId: string,
    attestation: unknown,
    name: string | null,
  ) =>
    request<LoginResponse>(
      "/api/auth/mfa/enroll/passkey/complete",
      { method: "POST", body: JSON.stringify({ challengeId, ceremonyId, attestation, name }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  passkeyLoginBegin: (userName: string | null) =>
    request<PasskeyOptionsResponse>(
      "/api/auth/passkey/begin",
      { method: "POST", body: JSON.stringify({ userName }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  passkeyLoginComplete: (ceremonyId: string, assertion: unknown) =>
    request<LoginResponse>(
      "/api/auth/passkey/complete",
      { method: "POST", body: JSON.stringify({ ceremonyId, assertion }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  registrationStatus: () =>
    request<RegistrationStatus>("/api/auth/registration", {}, { allowAuthRedirect: false }),

  register: (payload: RegisterRequest) =>
    request<RegisterResponse>(
      "/api/auth/register",
      { method: "POST", body: JSON.stringify(payload) },
      { allowAuthRedirect: false },
    ),

  verifyEmail: (token: string) =>
    request<{ message: string }>(
      "/api/auth/verify-email",
      { method: "POST", body: JSON.stringify({ token }) },
      { allowAuthRedirect: false },
    ),

  resendVerification: (userName: string) =>
    request<{ message: string }>(
      "/api/auth/verify-email/resend",
      { method: "POST", body: JSON.stringify({ userName }) },
      { allowAuthRedirect: false },
    ),

  invitationPreview: (token: string) =>
    request<InvitationPreview>(`/api/auth/invitations/${encodeURIComponent(token)}`, {}, {
      allowAuthRedirect: false,
    }),

  acceptInvitation: (token: string, password: string) =>
    request<{ userName: string }>(
      `/api/auth/invitations/${encodeURIComponent(token)}/accept`,
      { method: "POST", body: JSON.stringify({ password }) },
      { allowAuthRedirect: false },
    ),

  publicSecurityPolicy: () =>
    request<PublicSecurityPolicy>("/api/public/security-policy", {}, {
      allowAuthRedirect: false,
    }),
};
