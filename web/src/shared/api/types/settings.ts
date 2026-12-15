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
  issuer: string;
  initializedAt: string | null;
  databaseVersion: string | null;
  userCount: number;
  serverTime: string;
  uptimeSeconds: number;
}

/** 身份品牌：登录页、邮件与门户显示名，与控制面平台名是两处设置。 */
export interface IdentityBrandingSettings {
  platformName: string;
  smtp: SmtpSettingsView;
}

export interface UpdateIdentityBrandingSettings {
  platformName: string;
  smtp: SmtpSettingsInput | null;
}

export interface PlatformAlertSettingsInput {
  enabled: boolean;
  recipients: string[] | null;
  webhookUrl: string | null;
}

export interface PlatformAlertSettingsView {
  enabled: boolean;
  recipients: string[];
  webhookUrl: string | null;
}

export interface PlatformSettings {
  platformName: string;
  publicBaseUrl: string | null;
  smtp: SmtpSettingsView;
  platformAlerts: PlatformAlertSettingsView;
  initializedAt: string | null;
}

export interface UpdatePlatformSettings {
  platformName: string;
  publicBaseUrl: string;
  smtp: SmtpSettingsInput | null;
  platformAlerts?: PlatformAlertSettingsInput | null;
}

export interface TestEmailResult {
  success: boolean;
  error: string | null;
}

export interface BreakGlassStatus {
  initialized: boolean;
  enabled: boolean;
  updatedAt: string | null;
}

export interface BreakGlassRotateResult {
  generatedPassword: string | null;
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
