import type { SessionUser } from '../api/types';

export const ALL_PERMISSION = 'platform.admin';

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
