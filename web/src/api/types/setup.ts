import type { SmtpSettingsInput } from "./settings";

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

export interface CompleteSetupResponse {
  userId: string;
  userName: string;
  displayName: string;
}

export interface SetupTestEmailResult {
  success: boolean;
  error: string | null;
}
