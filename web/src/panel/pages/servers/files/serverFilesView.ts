import { breadcrumbs, isRootPath, normalizePath } from "./pathUtils";

export function normalizedRoots(roots: string[] | undefined): string[] {
  return (roots ?? []).map(normalizePath).filter(Boolean);
}

export function activeRootFor(normPath: string, roots: string[]): string {
  return roots
    .filter((root) => normPath === root || normPath.startsWith(root.replace(/\/+$/, "") + "/"))
    .sort((left, right) => right.length - left.length)[0] ?? roots[0] ?? "/";
}

export function isAtRoot(normPath: string, activeRoot: string): boolean {
  return isRootPath(normPath) || normPath === activeRoot;
}

export function crumbsFor(normPath: string, activeRoot: string): { label: string; path: string }[] {
  const all = breadcrumbs(normPath);
  if (activeRoot === "/") {
    return all;
  }
  const prefix = activeRoot.replace(/\/+$/, "") + "/";
  return all.filter((crumb) => crumb.path === activeRoot || crumb.path.startsWith(prefix));
}
