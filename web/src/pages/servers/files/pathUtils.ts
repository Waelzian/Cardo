export function joinPath(base: string, name: string): string {
  const trimmed = name.trim().replace(/^\/+|\/+$/g, "");
  const root = base === "/" ? "" : base.replace(/\/+$/g, "");
  return `${root}/${trimmed}`;
}

export function parentPath(path: string): string {
  if (!path || path === "/") {
    return "/";
  }

  const clean = path.replace(/\/+$/g, "");
  const index = clean.lastIndexOf("/");
  return index <= 0 ? "/" : clean.slice(0, index);
}

export function breadcrumbs(path: string): { label: string; path: string }[] {
  const parts = path.split("/").filter(Boolean);
  const items = [{ label: "/", path: "/" }];
  let current = "";

  for (const part of parts) {
    current += `/${part}`;
    items.push({ label: part, path: current });
  }

  return items;
}

export function defaultBrowsePath(roots: string[]): string {
  return roots[0] ?? "/";
}
