import { request } from "@/shared/api/http";
import type {
  BreakGlassLoginResponse,
  PanelConfig,
  PanelLogoutResponse,
  PanelSession,
} from "@/shared/api/types";

/** 面板 BFF 登录入口；浏览器不接触 access/refresh/id token。 */
export const panelAuthApi = {
  session: () =>
    request<PanelSession>("/api/panel/session", {}, {
      allowAuthRedirect: false,
      allowStepUp: false,
    }),

  config: () =>
    request<PanelConfig>("/api/public/panel-config", {}, {
      allowAuthRedirect: false,
      allowStepUp: false,
    }),

  logout: () =>
    request<PanelLogoutResponse>("/auth/logout", { method: "POST" }, {
      allowAuthRedirect: false,
      allowStepUp: false,
    }),

  breakGlass: (password: string) =>
    request<BreakGlassLoginResponse>(
      "/auth/break-glass",
      { method: "POST", body: JSON.stringify({ password }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),
};
