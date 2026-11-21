import { request } from "./http";
import type {
  OidcSettings,
  PlatformInfo,
  PlatformSettings,
  SecuritySettings,
  TestEmailResult,
  UpdateOidcSettings,
  UpdatePlatformSettings,
} from "./types";

export const settingsApi = {
  platform: () => request<PlatformSettings>("/api/identity/settings/platform"),

  updatePlatform: (payload: UpdatePlatformSettings) =>
    request<PlatformSettings>("/api/identity/settings/platform", {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  testEmail: (to: string) =>
    request<TestEmailResult>("/api/identity/settings/email/test", {
      method: "POST",
      body: JSON.stringify({ to }),
    }),

  security: () => request<SecuritySettings>("/api/identity/settings/security"),

  updateSecurity: (payload: SecuritySettings) =>
    request<SecuritySettings>("/api/identity/settings/security", {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  oidc: () => request<OidcSettings>("/api/identity/settings/oidc"),

  updateOidc: (payload: UpdateOidcSettings) =>
    request<OidcSettings>("/api/identity/settings/oidc", {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  info: () => request<PlatformInfo>("/api/identity/settings/info"),
};
