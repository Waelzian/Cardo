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

export interface TotpBegin {
  secret: string;
  otpAuthUri: string;
}

export interface PasskeyOptionsResponse {
  ceremonyId: string;
  options: unknown;
}
