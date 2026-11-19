export interface SessionInfo {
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
}

export interface PasskeyInfo {
  id: string;
  name: string;
  isDiscoverable: boolean;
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
  passkeys: PasskeyInfo[];
  sessions: SessionInfo[];
}

export interface StepUpMethods {
  password: boolean;
  totp: boolean;
  passkey: boolean;
}

export interface StepUpRequest {
  method: 'pwd' | 'otp' | 'fido';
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

export interface PasskeyOptionsResponse {
  ceremonyId: string;
  options: unknown;
}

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
