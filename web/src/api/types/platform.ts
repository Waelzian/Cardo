export interface SetupStatus {
  initialized: boolean;
  databaseConnected: boolean;
  databaseVersion: string | null;
  connectionTarget: string | null;
  platformName: string;
  publicBaseUrl: string | null;
  error: string | null;
}

export interface TestDatabaseResult {
  success: boolean;
  serverVersion: string | null;
  error: string | null;
}

export interface CompleteSetupRequest {
  platformName: string;
  publicBaseUrl: string;
  userName: string;
  email: string | null;
  displayName: string | null;
  password: string;
  smtp: SmtpSettingsInput | null;
}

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

export interface PlatformSettings {
  platformName: string;
  publicBaseUrl: string | null;
  smtp: SmtpSettingsView;
}

export interface UpdatePlatformSettingsRequest {
  platformName: string;
  publicBaseUrl: string;
  smtp: SmtpSettingsInput | null;
}

export interface TestEmailResult {
  success: boolean;
  error: string | null;
}

export type MfaPolicy = 'disabled' | 'optional' | 'required';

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

export type UpdateSecuritySettingsRequest = SecuritySettings;

export interface PublicSecurityPolicy {
  selfRegistrationEnabled: boolean;
  emailDeliveryAvailable: boolean;
  passwordMinLength: number;
  passwordRequireLetter: boolean;
  passwordRequireDigit: boolean;
  mfaPolicy: MfaPolicy;
  totpEnabled: boolean;
  passkeyEnabled: boolean;
}
