import { request } from './http';
import type {
  CompleteSetupRequest,
  SetupStatus,
  SmtpSettingsInput,
  TestDatabaseResult,
  TestEmailResult,
} from './types';

export const setupApi = {
  setupStatus: () => request<SetupStatus>('/api/setup/status'),
  testDatabase: () => request<TestDatabaseResult>('/api/setup/test-database', { method: 'POST' }),
  testSetupEmail: (smtp: SmtpSettingsInput, to: string) =>
    request<TestEmailResult>('/api/setup/test-email', {
      method: 'POST',
      body: JSON.stringify({ smtp, to }),
    }),
  completeSetup: (payload: CompleteSetupRequest) =>
    request<{ userId: string; userName: string; displayName: string }>('/api/setup/complete', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
};
