import type { SessionUser } from '../api/types';

export const ALL_PERMISSION = 'platform.admin';

/** 权限的中文名，用于无权限提示。 */
const PERMISSION_LABELS: Record<string, string> = {
  'platform.read': '平台概览',
  'users.read': '用户管理',
  'groups.read': '用户组管理',
  'clients.read': '应用管理',
  'resources.read': '资源管理',
  'roles.read': '角色管理',
  'signing_keys.read': '签名密钥',
  'platform.settings.read': '平台设置',
};

export function permissionLabel(permission: string) {
  return PERMISSION_LABELS[permission] ?? permission;
}

export function hasPermission(user: SessionUser | null | undefined, permission: string) {
  if (!user) {
    return false;
  }

  return user.permissions.includes(ALL_PERMISSION) || user.permissions.includes(permission);
}

export function hasAnyPermission(user: SessionUser | null | undefined, permissions: string[]) {
  return permissions.some((permission) => hasPermission(user, permission));
}

export function hasAdminAccess(user: SessionUser | null | undefined) {
  return Boolean(user && (user.permissions.length > 0 || user.isPlatformAdmin));
}

export function adminHome(user: SessionUser | null | undefined) {
  if (!user) {
    return '/login';
  }

  const candidates: Array<[string, string]> = [
    ['platform.read', '/admin'],
    ['users.read', '/admin/users'],
    ['groups.read', '/admin/groups'],
    ['clients.read', '/admin/clients'],
    ['resources.read', '/admin/resources'],
    ['roles.read', '/admin/roles'],
    ['signing_keys.read', '/admin/signing-keys'],
    ['platform.settings.read', '/admin/settings'],
  ];

  const match = candidates.find(([permission]) => hasPermission(user, permission));
  return match?.[1] ?? '/account/security';
}

export function userHome(user: SessionUser | null | undefined) {
  return hasAdminAccess(user) ? adminHome(user) : user ? '/account/security' : '/login';
}
