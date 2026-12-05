import type { MessageKey } from "@/shared/i18n/messages";

const PERMISSION_KEYS: Record<string, MessageKey> = {
  "platform.admin": "permissions.platform.admin",
  "platform.read": "permissions.platform.read",
  "platform.settings.read": "permissions.platform.settings.read",
  "platform.settings.write": "permissions.platform.settings.write",
  "users.read": "permissions.users.read",
  "users.write": "permissions.users.write",
  "groups.read": "permissions.groups.read",
  "groups.write": "permissions.groups.write",
  "sessions.read": "permissions.sessions.read",
  "sessions.revoke": "permissions.sessions.revoke",
  "clients.read": "permissions.clients.read",
  "clients.write": "permissions.clients.write",
  "resources.read": "permissions.resources.read",
  "resources.write": "permissions.resources.write",
  "roles.read": "permissions.roles.read",
  "roles.write": "permissions.roles.write",
  "signing_keys.read": "permissions.signing_keys.read",
  "signing_keys.rotate": "permissions.signing_keys.rotate",
  "audit.read": "permissions.audit.read",
  "gateway.read": "permissions.gateway.read",
  "gateway.write": "permissions.gateway.write",
  "gateway.publish": "permissions.gateway.publish",
  "servers.read": "permissions.servers.read",
  "servers.write": "permissions.servers.write",
  "servers.operate": "permissions.servers.operate",
  "servers.terminal": "permissions.servers.terminal",
  "servers.files": "permissions.servers.files",
  "servers.approve": "permissions.servers.approve",
  "apps.read": "permissions.apps.read",
  "apps.write": "permissions.apps.write",
  "apps.deploy": "permissions.apps.deploy",
  "apps.approve": "permissions.apps.approve",
  "certificates.read": "permissions.certificates.read",
  "certificates.write": "permissions.certificates.write",
};

const GROUP_KEYS: Record<string, MessageKey> = {
  平台: "permissions.group.platform",
  用户与组: "permissions.group.users",
  应用与授权: "permissions.group.oidc",
  角色与密钥: "permissions.group.roles",
  网关: "permissions.group.gateway",
  服务器: "permissions.group.servers",
  应用商店: "permissions.group.apps",
  证书: "permissions.group.certificates",
};

export function permissionKey(value: string): MessageKey | null {
  return PERMISSION_KEYS[value] ?? null;
}

export function permissionGroupKey(group: string): MessageKey | null {
  return GROUP_KEYS[group] ?? null;
}
