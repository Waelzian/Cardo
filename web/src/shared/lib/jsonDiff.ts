import type { ChangesetFieldChange } from "@/shared/api/types";

function isRecord(value: unknown): value is Record<string, unknown> {
  return Boolean(value) && typeof value === "object" && !Array.isArray(value);
}

function collect(before: unknown, after: unknown, path: string, changes: ChangesetFieldChange[]) {
  if (JSON.stringify(before) === JSON.stringify(after)) {
    return;
  }

  if (isRecord(before) && isRecord(after)) {
    const keys = [...new Set([...Object.keys(after), ...Object.keys(before)])];
    for (const key of keys) {
      const childPath = path ? `${path}.${key}` : key;
      const hadBefore = Object.prototype.hasOwnProperty.call(before, key);
      const hasAfter = Object.prototype.hasOwnProperty.call(after, key);
      if (!hadBefore) {
        changes.push({ path: childPath, change: "added", before: null, after: after[key] });
      } else if (!hasAfter) {
        changes.push({ path: childPath, change: "removed", before: before[key], after: null });
      } else {
        collect(before[key], after[key], childPath, changes);
      }
    }
    return;
  }

  if (Array.isArray(before) && Array.isArray(after)) {
    const length = Math.max(before.length, after.length);
    for (let index = 0; index < length; index += 1) {
      const childPath = `${path}[${index}]`;
      if (index >= before.length) {
        changes.push({ path: childPath, change: "added", before: null, after: after[index] });
      } else if (index >= after.length) {
        changes.push({ path: childPath, change: "removed", before: before[index], after: null });
      } else {
        collect(before[index], after[index], childPath, changes);
      }
    }
    return;
  }

  changes.push({ path: path || "(value)", change: "modified", before, after });
}

/** 与后端口径一致的 JSON 字段级差异，供漂移详情即时渲染。 */
export function diffJsonValues(before: unknown, after: unknown): ChangesetFieldChange[] {
  const changes: ChangesetFieldChange[] = [];
  collect(before, after, "", changes);
  return changes;
}
