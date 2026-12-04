import type { SmtpSettingsInput } from "./settings";

export interface SetupStatus {
  controlInitialized: boolean;
  idpInitialized: boolean;
  idpReachable: boolean;
  idpIssuer: string | null;
  platformName: string;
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

export interface CompleteSetupResponse {
  userId: string;
  userName: string;
  displayName: string;
  issuer: string;
}

export interface SetupTestEmailResult {
  success: boolean;
  error: string | null;
}
