import { modules } from "./routing/navModules";
import type { NavGroup, NavItem, NavModule } from "./routing/navTypes";

export type { NavGroup, NavItem, NavModule } from "./routing/navTypes";
export { modules, settingsItem } from "./routing/navModules";

/** 仅在按网关部署隔离的页面展示顶栏网关选择器。 */
export function needsDeploymentScope(pathname: string): boolean {
  return (pathname.startsWith("/gateway/") && pathname !== "/gateway/registry")
    || pathname === "/certificates/bindings";
}

/** 仅在后端实际消费 X-Cardo-Environment 的页面展示顶栏环境选择器。 */
export function needsEnvironmentScope(pathname: string): boolean {
  return pathname === "/nodes"
    || pathname.startsWith("/nodes/")
    || pathname === "/apps"
    || pathname.startsWith("/apps/")
    || pathname.startsWith("/gateway/")
    || pathname === "/certificates/bindings"
    || pathname === "/observe/gateways";
}

export function itemMatches(item: NavItem, pathname: string): boolean {
  return item.match ? item.match(pathname) : pathname === item.to;
}

/** Item-level gate: `permissions` is any-of, `permission` is a single requirement. */
export function itemVisible(item: NavItem, can: (permission: string) => boolean): boolean {
  if (item.allPermissions && !item.allPermissions.every(can)) {
    return false;
  }

  if (item.permissions) {
    return item.permissions.some(can);
  }

  return !item.permission || can(item.permission);
}

export function findModule(pathname: string): NavModule | undefined {
  return modules.find((module) => module.match(pathname));
}

export function findActiveItem(pathname: string): NavItem | undefined {
  const module = findModule(pathname);
  if (!module) {
    return undefined;
  }

  for (const group of module.groups) {
    for (const item of group.items) {
      if (itemMatches(item, pathname)) {
        return item;
      }
    }
  }

  return undefined;
}

export function findActiveGroup(pathname: string): NavGroup | undefined {
  const module = findModule(pathname);
  if (!module) {
    return undefined;
  }

  return module.groups.find((group) => group.items.some((item) => itemMatches(item, pathname)));
}

export function moduleVisible(module: NavModule, can: (permission: string) => boolean): boolean {
  return module.permissions.some(can)
    && (module.groups.length === 0
      || module.groups.some((group) => group.items.some((item) => itemVisible(item, can))));
}

export function moduleHome(module: NavModule, can: (permission: string) => boolean): string {
  for (const group of module.groups) {
    for (const item of group.items) {
      if (itemVisible(item, can)) {
        return item.to;
      }
    }
  }

  return module.to;
}

export function moduleSubnavCount(module: NavModule, can: (permission: string) => boolean): number {
  return module.groups.reduce(
    (count, group) => count + group.items.filter((item) => itemVisible(item, can)).length,
    0,
  );
}

export function hasSubnav(pathname: string, can: (permission: string) => boolean): boolean {
  const module = findModule(pathname);
  return Boolean(module && moduleSubnavCount(module, can) > 1);
}
