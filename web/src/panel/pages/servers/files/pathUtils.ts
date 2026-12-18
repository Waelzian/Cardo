/** 统一路径分隔符并去除多余斜杠；盘符路径保留 `C:/...` 形式。 */
export function normalizePath(path: string): string {
  if (!path) {
    return "";
  }

  let value = path.replace(/\\/g, "/");
  if (!value) {
    return "";
  }

  const unc = value.startsWith("//");
  value = value.replace(/\/+/g, "/");
  if (unc) {
    value = `/${value}`;
  }

  const drive = /^([A-Za-z]:)(.*)$/.exec(value);
  if (drive) {
    const letter = drive[1];
    const rest = drive[2].replace(/^\/+|\/+$/g, "");
    return rest ? `${letter}/${rest}` : `${letter}/`;
  }

  if (value === "/") {
    return "/";
  }

  const trimmed = value.replace(/\/+$/g, "");
  return trimmed || (unc ? "//" : "/");
}

export function joinPath(base: string, name: string): string {
  const normalizedBase = normalizePath(base) || "/";
  const trimmed = name.trim().replace(/\\/g, "/").replace(/^\/+|\/+$/g, "");
  const root = normalizedBase === "/" ? "" : normalizedBase.replace(/\/+$/g, "");
  if (!trimmed) {
    return root ? `${root}/` : "/";
  }
  return `${root}/${trimmed}`;
}

/** Windows 盘符虚拟根：`C:` 与 `C:/`。 */
export function isDrivePath(path: string): boolean {
  return /^[A-Za-z]:(\/|$)/.test(normalizePath(path));
}

export function isRootPath(path: string): boolean {
  const normalized = normalizePath(path);
  return !normalized || normalized === "/" || /^[A-Za-z]:\/?$/.test(normalized);
}

export function parentPath(path: string): string {
  const normalized = normalizePath(path);
  if (!normalized || normalized === "/") {
    return "/";
  }

  if (/^[A-Za-z]:\/$/.test(normalized)) {
    return "/";
  }

  const clean = normalized.replace(/\/+$/g, "");
  if (/^[A-Za-z]:$/.test(clean)) {
    return "/";
  }

  const index = clean.lastIndexOf("/");
  if (index <= 0) {
    return "/";
  }

  const parent = clean.slice(0, index);
  return /^[A-Za-z]:$/.test(parent) ? `${parent}/` : parent;
}

export function breadcrumbs(path: string): { label: string; path: string }[] {
  const normalized = normalizePath(path);
  const parts = normalized.split("/").filter(Boolean);
  const drive = parts.length > 0 && /^[A-Za-z]:$/.test(parts[0]);
  const items = [{ label: "/", path: "/" }];
  let current = drive ? parts[0] : "";

  if (drive) {
    items.push({ label: parts[0], path: `${parts[0]}/` });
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
