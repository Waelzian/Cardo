export interface SmtpSettingsInput {
  enabled: boolean;
  host: string | null;
  port: number | null;
  user: string | null;
  password: string | null;
  from: string | null;
  useStartTls: boolean;
}

export interface SmtpSettingsView {
  enabled: boolean;
  host: string | null;
  port: number;
  user: string | null;
  hasPassword: boolean;
  from: string | null;
  useStartTls: boolean;
}

export interface PlatformInfo {
  platformName: string;
  version: string;
  publicBaseUrl: string | null;
  initializedAt: string | null;
  databaseVersion: string | null;
  userCount: number;
  serverTime: string;
  uptimeSeconds: number;
}

export interface CertificateAlertSettingsInput {
  enabled: boolean;
  recipients: string[];
}

export interface CertificateAlertSettingsView {
  enabled: boolean;
  recipients: string[];
}

export interface PlatformSettings {
  platformName: string;
  publicBaseUrl: string | null;
  smtp: SmtpSettingsView;
  certificateAlerts: CertificateAlertSettingsView;
}

export interface UpdatePlatformSettings {
  platformName: string;
  publicBaseUrl: string;
  smtp: SmtpSettingsInput | null;
  certificateAlerts: CertificateAlertSettingsInput | null;
}

export interface TestEmailResult {
  success: boolean;
  error: string | null;
}

export type MfaPolicy = "disabled" | "optional" | "required";

export interface SecuritySettings {
  selfRegistrationEnabled: boolean;
  passwordMinLength: number;
  passwordRequireLetter: boolean;
  passwordRequireDigit: boolean;
  passwordRevokeOtherSessions: boolean;
  mfaPolicy: MfaPolicy;
  mfaPasskeySatisfies: boolean;
  mfaTotpEnabled: boolean;
  mfaPasskeyEnabled: boolean;
  lockoutMaxAttempts: number;
  lockoutDurationMinutes: number;
  sessionLifetimeHours: number;
  sessionAbsoluteLifetimeHours: number;
  sessionAdminAbsoluteLifetimeHours: number;
  sessionStepUpWindowMinutes: number;
  invitationLifetimeHours: number;
  emailVerificationLifetimeHours: number;
}

export interface UpdateOidcSettings {
  accessTokenLifetimeSeconds: number;
  idTokenLifetimeSeconds: number;
  refreshTokenLifetimeDays: number;
  authorizationCodeLifetimeSeconds: number;
  deviceCodeLifetimeSeconds: number;
  devicePollIntervalSeconds: number;
  internalTokenLifetimeSeconds: number;
  internalTokenGroupsLimit: number;
}

export interface OidcSettings {
  accessTokenLifetimeSeconds: number;
  idTokenLifetimeSeconds: number;
  refreshTokenLifetimeDays: number;
  authorizationCodeLifetimeSeconds: number;
  deviceCodeLifetimeSeconds: number;
  devicePollIntervalSeconds: number;
  internalTokenLifetimeSeconds: number;
  internalTokenGroupsLimit: number;
  maxAccessTokenLifetimeSeconds: number;
  maxIdTokenLifetimeSeconds: number;
  maxRefreshTokenLifetimeDays: number;
}
