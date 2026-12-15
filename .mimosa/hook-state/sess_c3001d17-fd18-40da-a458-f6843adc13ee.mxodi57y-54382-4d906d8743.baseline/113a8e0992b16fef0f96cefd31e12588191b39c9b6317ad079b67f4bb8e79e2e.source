/** 控制面板 BFF 会话；浏览器只拿得到这些字段，令牌始终在服务端。 */
export interface PanelSession {
  /** 与 userId 相同，兼容既有页面按 id 读取当前操作者。 */
  id: string;
  userId: string;
  userName: string;
  displayName: string;
  email: string | null;
  permissions: string[];
  roles: string[];
  authTime: string;
  elevatedAt: string | null;
  breakGlass: boolean;
  idpIssuer: string;
  /** 由 roles/permissions 推导，供现有权限判断复用。 */
  isPlatformAdmin: boolean;
}

export interface PanelConfig {
  idpIssuer: string;
  breakGlassEnabled: boolean;
  platformName: string;
}

export interface BreakGlassLoginResponse {
  userId: string;
  userName: string;
  displayName: string;
  expiresAt: string;
}

export interface PanelLogoutResponse {
  endSessionUrl: string;
}
