/** 面板会话与门户会话都满足这个最小形状。 */
export interface SessionIdentity {
  permissions: string[];
  roles?: string[];
  isPlatformAdmin?: boolean;
}

export const PERMISSIONS = {
  platformAdmin: "platform.admin",
  platformRead: "platform.read",
  platformSettingsRead: "platform.settings.read",
  platformSettingsWrite: "platform.settings.write",
  usersRead: "users.read",
  usersWrite: "users.write",
  groupsRead: "groups.read",
  groupsWrite: "groups.write",
  sessionsRead: "sessions.read",
  sessionsRevoke: "sessions.revoke",
  clientsRead: "clients.read",
  clientsWrite: "clients.write",
  resourcesRead: "resources.read",
  resourcesWrite: "resources.write",
  rolesRead: "roles.read",
  rolesWrite: "roles.write",
  signingKeysRead: "signing_keys.read",
  signingKeysRotate: "signing_keys.rotate",
  gatewayRead: "gateway.read",
  gatewayWrite: "gateway.write",
  gatewayPublish: "gateway.publish",
  serversRead: "servers.read",
  serversWrite: "servers.write",
  serversOperate: "servers.operate",
  serversTerminal: "servers.terminal",
  serversFiles: "servers.files",
  serversApprove: "servers.approve",
  appsRead: "apps.read",
  appsWrite: "apps.write",
  appsDeploy: "apps.deploy",
  appsApprove: "apps.approve",
  certificatesRead: "certificates.read",
  certificatesWrite: "certificates.write",
  auditRead: "audit.read",
} as const;

export function hasPermission(
  user: SessionIdentity | null | undefined,
  permission: string,
): boolean {
  if (!user) {
    return false;
  }

  return user.isPlatformAdmin === true
    || user.permissions.includes(PERMISSIONS.platformAdmin)
    || user.permissions.includes(permission);
}

export function hasAnyPermission(
  user: SessionIdentity | null | undefined,
  permissions: string[],
): boolean {
  return permissions.some((permission) => hasPermission(user, permission));
}

export function homePathFor(user: SessionIdentity | null | undefined): string {
  if (!user) {
    return "/login";
  }

  if (hasPermission(user, PERMISSIONS.platformRead)) {
    return "/overview";
  }

  if (hasPermission(user, PERMISSIONS.auditRead)) {
    return "/audit";
  }

  if (hasPermission(user, PERMISSIONS.serversRead)) {
    return "/nodes";
  }

  if (hasPermission(user, PERMISSIONS.appsRead)) {
    return "/apps/deployments";
  }

  if (hasPermission(user, PERMISSIONS.gatewayRead)) {
    return "/gateway/registry";
  }

  if (hasPermission(user, PERMISSIONS.certificatesRead)) {
    return "/certificates";
  }

  if (hasPermission(user, PERMISSIONS.usersRead)) {
    return "/identity/users";
  }

  if (hasPermission(user, PERMISSIONS.groupsRead)) {
    return "/identity/groups";
  }

  if (hasPermission(user, PERMISSIONS.rolesRead)) {
    return "/identity/roles";
  }

  if (hasPermission(user, PERMISSIONS.clientsRead)) {
    return "/identity/clients";
  }

  if (hasPermission(user, PERMISSIONS.resourcesRead)) {
    return "/identity/resources";
  }

  if (hasPermission(user, PERMISSIONS.signingKeysRead)) {
    return "/identity/signing-keys";
  }

  if (hasPermission(user, PERMISSIONS.platformSettingsRead)) {
    return "/settings";
  }

  return "/login";
}
