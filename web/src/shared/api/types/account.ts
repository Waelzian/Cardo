export interface AccountProfile {
  userName: string;
  displayName: string;
  email: string | null;
  emailVerified: boolean;
  createdAt: string;
  lastLoginAt: string | null;
  canChangeEmail: boolean;
}

export interface ChangePasswordResult {
  revokedSessions: number;
}

export interface AccountSessionInfo {
  id: string;
  ip: string | null;
  device: string | null;
  browser: string | null;
  os: string | null;
  authMethod: string;
  amr: string[];
  createdAt: string;
  lastSeenAt: string;
  expiresAt: string;
  absoluteExpiresAt: string;
  isCurrent: boolean;
  active: boolean;
  refreshable: boolean;
}

export interface PasskeyInfo {
  id: string;
  name: string;
  isDiscoverable: boolean;
  mfaEligible: boolean;
  createdAt: string;
  lastUsedAt: string | null;
}

export interface AccountSecurity {
  mfaMethods: string[];
  mfaRequired: boolean;
  mfaPolicy: string;
  totpEnabled: boolean;
  passkeyEnabled: boolean;
  passkeySatisfiesMfa: boolean;
  totpBound: boolean;
  recoveryCodesRemaining: number;
  passkeys: PasskeyInfo[];
  sessions: AccountSessionInfo[];
}

export interface AuthorizedScope {
  name: string;
  displayName: string;
  source: string;
  isOfflineAccess: boolean;
  revocable: boolean;
  grantedAt: string;
}

export interface AuthorizedClient {
  id: string;
  clientId: string;
  displayName: string;
  resourceId: string | null;
  resourceIdentifier: string | null;
  resourceDisplayName: string | null;
  preauthorized: boolean;
  grantedAt: string;
  scopes: AuthorizedScope[];
}

export interface StepUpMethods {
  password: boolean;
  totp: boolean;
  passkey: boolean;
  recovery: boolean;
}

export interface StepUpReturnOrigins {
  origins: string[];
}

export type StepUpMethod = "pwd" | "otp" | "fido" | "recovery";

export interface StepUpRequest {
  method: StepUpMethod;
  password?: string | null;
  code?: string | null;
  ceremonyId?: string | null;
  assertion?: unknown;
}

export interface StepUpResult {
  elevatedAt: string;
  method: string;
  windowSeconds: number;
}

export interface TotpBegin {
  secret: string;
  otpAuthUri: string;
}

export interface TotpConfirmResult {
  recoveryCodes: string[];
}

export interface PasskeyCreateResult {
  passkey: PasskeyInfo;
  recoveryCodes: string[];
}

export interface RecoveryCodesStatus {
  remaining: number;
}

export interface RecoveryCodesResult {
  codes: string[];
}
