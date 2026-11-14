import { request } from './http';
import type {
  PlatformInfo,
  PlatformSettings,
  SecuritySettings,
  TestEmailResult,
  UpdatePlatformSettingsRequest,
  UpdateSecuritySettingsRequest,
} from './types';

export const platformApi = {
  platformInfo: () => request<PlatformInfo>('/api/platform/info'),
  platformSettings: () => request<PlatformSettings>('/api/platform/settings'),
  updateSettings: (payload: UpdatePlatformSettingsRequest) =>
    request<PlatformSettings>('/api/platform/settings', {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),
  testEmail: (to: string) =>
    request<TestEmailResult>('/api/platform/email/test', {
      method: 'POST',
      body: JSON.stringify({ to }),
    }),
  platformSecurity: () => request<SecuritySettings>('/api/platform/security'),
  updateSecuritySettings: (payload: UpdateSecuritySettingsRequest) =>
    request<SecuritySettings>('/api/platform/security', {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),
};
