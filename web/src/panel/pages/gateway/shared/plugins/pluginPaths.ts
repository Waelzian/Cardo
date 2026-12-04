export type PluginObject = Record<string, unknown>;

function isPlainObject(value: unknown): value is PluginObject {
  return Boolean(value) && typeof value === "object" && !Array.isArray(value);
}

/** 按点路径读取嵌套值；字段名本身可以包含点（如 headers.set）。 */
export function getPath(source: unknown, path: string): unknown {
  let current = source;

  for (const key of path.split(".")) {
    if (!isPlainObject(current)) {
      return undefined;
    }

    current = current[key];
  }

  return current;
}

/** 按点路径写入嵌套值，返回新对象；value 为 undefined 时删除该键。 */
export function setPath(source: PluginObject, path: string, value: unknown): PluginObject {
  const [head, ...rest] = path.split(".");
  const next = { ...source };

  if (rest.length === 0) {
    if (value === undefined) {
      delete next[head];
    } else {
      next[head] = value;
    }

    return next;
  }

  const child = isPlainObject(source[head]) ? source[head] : {};
  next[head] = setPath(child, rest.join("."), value);
  return next;
}

export function isBlankValue(value: unknown): boolean {
  if (value === undefined || value === null) {
    return true;
  }

  if (typeof value === "string") {
    return value.length === 0;
  }

  if (Array.isArray(value)) {
    return value.length === 0;
  }

  if (isPlainObject(value)) {
    return Object.keys(value).length === 0;
  }

  return false;
}

/**
 * 递归清理空值：空字符串、null、空数组、空对象都不进入 payload；
 * 映射对象的空键与空值一并丢弃。
 */
export function cleanValue(value: unknown): unknown {
  if (Array.isArray(value)) {
    const items = value
      .map((item) => cleanValue(item))
      .filter((item) => !isBlankValue(item));

    return items.length === 0 ? undefined : items;
  }

  if (isPlainObject(value)) {
    const result: PluginObject = {};

    for (const [key, child] of Object.entries(value)) {
      if (!key.trim()) {
        continue;
      }

      const cleaned = cleanValue(child);

      if (!isBlankValue(cleaned)) {
        result[key] = cleaned;
      }
    }

    return Object.keys(result).length === 0 ? undefined : result;
  }

  return value;
}

export function cleanPlugin(plugin: PluginObject): PluginObject {
  return (cleanValue(plugin) as PluginObject | undefined) ?? {};
}

export const SECRET_MARKER_PREFIX = "__cardo_secret__";

export function isSecretMarker(value: unknown): boolean {
  return typeof value === "string" && value.startsWith(SECRET_MARKER_PREFIX);
}

/**
 * JSON 模式不显示密钥占位符：替换为空字符串，保存时后端保持原密钥。
 * 用户明确填入新值时才会覆盖。
 */
export function stripSecretMarkers(plugin: PluginObject, paths: string[]): PluginObject {
  let next = plugin;

  for (const path of paths) {
    if (isSecretMarker(getPath(next, path))) {
      next = setPath(next, path, "");
    }
  }

  return next;
}
