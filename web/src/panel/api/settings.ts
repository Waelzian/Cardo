import { request } from "@/shared/api/http";
import type {
  AlertChannel,
  BreakGlassRotateResult,
  BreakGlassStatus,
  CreateAlertChannelPayload,
  IdentityBrandingSettings,
  OidcSettings,
  PlatformInfo,
  PlatformSettings,
  SecuritySettings,
  TestAlertChannelResult,
  TestEmailResult,
  UpdateAlertChannelPayload,
  UpdateIdentityBrandingSettings,
  UpdateOidcSettings,
  UpdatePlatformSettings,
} from "@/shared/api/types";

export const settingsApi = {
  // 控制面：平台名、公开地址、告警 SMTP、证书提醒。
  control: () => request<PlatformSettings>("/api/control/settings"),

  updateControl: (payload: UpdatePlatformSettings) =>
    request<PlatformSettings>("/api/control/settings", {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  testControlEmail: (to: string) =>
    request<TestEmailResult>("/api/control/settings/email/test", {
      method: "POST",
      body: JSON.stringify({ to }),
    }),

  // 身份服务：登录页/邮件品牌、身份邮件 SMTP、安全策略与 OIDC。
  branding: () =>
    request<IdentityBrandingSettings>("/api/identity/settings/branding"),

  updateBranding: (payload: UpdateIdentityBrandingSettings) =>
    request<IdentityBrandingSettings>("/api/identity/settings/branding", {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  testIdentityEmail: (to: string) =>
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

export const breakGlassApi = {
  status: () => request<BreakGlassStatus>("/api/panel/break-glass"),

  rotate: (password?: string) =>
    request<BreakGlassRotateResult>("/api/panel/break-glass/rotate", {
      method: "POST",
      body: JSON.stringify({ password: password?.trim() || null }),
    }),

  disable: () =>
    request<void>("/api/panel/break-glass/disable", { method: "POST" }),

  enable: () =>
    request<void>("/api/panel/break-glass/enable", { method: "POST" }),
};

export const alertChannelsApi = {
  list: () => request<AlertChannel[]>("/api/control/settings/alert-channels"),

  create: (payload: CreateAlertChannelPayload) =>
    request<AlertChannel>("/api/control/settings/alert-channels", {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  update: (id: string, payload: UpdateAlertChannelPayload) =>
    request<AlertChannel>(`/api/control/settings/alert-channels/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  remove: (id: string) =>
    request<void>(`/api/control/settings/alert-channels/${id}`, {
      method: "DELETE",
    }),

  test: (id: string) =>
    request<TestAlertChannelResult>(`/api/control/settings/alert-channels/${id}/test`, {
      method: "POST",
    }),
};
