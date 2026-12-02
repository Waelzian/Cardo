export function joinPath(base: string, name: string): string {
  const trimmed = name.trim().replace(/^\/+|\/+$/g, "");
  const root = base === "/" ? "" : base.replace(/\/+$/g, "");
  return `${root}/${trimmed}`;
}

/** Windows 盘符虚拟根：`C:` 与 `C:/`。 */
export function isDrivePath(path: string): boolean {
  return /^[A-Za-z]:(\/|$)/.test(path);
}

export function isRootPath(path: string): boolean {
  return !path || path === "/" || /^[A-Za-z]:\/?$/.test(path);
}

export function parentPath(path: string): string {
  if (!path || path === "/") {
    return "/";
  }

  const clean = path.replace(/\/+$/g, "");

  if (/^[A-Za-z]:$/.test(clean)) {
    return "/";
  }

  const index = clean.lastIndexOf("/");
  return index <= 0 ? "/" : clean.slice(0, index);
}

export function breadcrumbs(path: string): { label: string; path: string }[] {
  const parts = path.split("/").filter(Boolean);
  const drive = parts.length > 0 && /^[A-Za-z]:$/.test(parts[0]);
  const items = [{ label: "/", path: "/" }];
  let current = drive ? parts[0] : "";

  if (drive) {
    items.push({ label: parts[0], path: parts[0] });
    parts.shift();
  }

  for (const part of parts) {
    current += `/${part}`;
    items.push({ label: part, path: current });
  }

  return items;
}

export function defaultBrowsePath(): string {
  return "/";
}
