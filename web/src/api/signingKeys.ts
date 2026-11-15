import { request } from './http';
import type { OidcSettingsInfo, SigningKeyInfo, UpdateOidcSettingsRequest } from './types';

export const signingKeysApi = {
  list: () => request<SigningKeyInfo[]>('/api/signing-keys'),
  rotate: () => request<SigningKeyInfo>('/api/signing-keys/rotate', { method: 'POST' }),
};

export const oidcSettingsApi = {
  get: () => request<OidcSettingsInfo>('/api/platform/oidc'),
  update: (payload: UpdateOidcSettingsRequest) =>
    request<OidcSettingsInfo>('/api/platform/oidc', {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),
};
