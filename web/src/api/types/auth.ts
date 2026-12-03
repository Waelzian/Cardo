export type UserStatus = "pending" | "active" | "disabled";

export interface SessionUser {
  id: string;
  userName: string;
  displayName: string;
  email: string | null;
  roles: string[];
  permissions: string[];
  isPlatformAdmin: boolean;
  status: UserStatus;
  mfaMethods: string[];
  mfaRequired: boolean;
}

export interface LoginResponse {
  status: "ok" | "mfa_required" | "mfa_enrollment_required";
  challengeId: string | null;
  allowedMethods: string[] | null;
  user: SessionUser | null;
  recoveryCodes: string[] | null;
}

export interface LogoutResponse {
  activeUser: SessionUser | null;
}

export interface BrowserAccount {
  userId: string;
  userName: string;
  displayName: string;
  isCurrent: boolean;
  requiresReauth: boolean;
}

export interface AccountsResponse {
  accounts: BrowserAccount[];
  maxAccounts: number;
}

export interface AccountActivationResponse {
  user: SessionUser;
}

export interface AccountSessionResponse {
  activeUser: SessionUser | null;
}

export interface TotpEnrollBegin {
  challengeId: string;
  secret: string;
  otpAuthUri: string;
}

export interface PasskeyOptionsResponse {
  ceremonyId: string;
  options: Record<string, unknown>;
}

export interface RegistrationStatus {
  enabled: boolean;
  emailDeliveryAvailable: boolean;
}

export interface PublicSecurityPolicy {
  selfRegistrationEnabled: boolean;
  emailDeliveryAvailable: boolean;
  passwordMinLength: number;
  passwordRequireLetter: boolean;
  passwordRequireDigit: boolean;
  mfaPolicy: "disabled" | "optional" | "required";
  totpEnabled: boolean;
  passkeyEnabled: boolean;
}

export interface RegisterRequest {
  userName: string;
  email: string;
  displayName: string;
  password: string;
}

export interface RegisterResponse {
  userName: string;
  status: string;
}

export interface InvitationPreview {
  userName: string;
  displayName: string;
  email: string | null;
  expiresAt: string;
}
