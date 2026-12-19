import type { MessageKey } from "@/shared/i18n/messages";

export type QuotaKind = "int" | "float";

export function parseBindPaths(text: string): string[] {
  return text.split(/[\r\n,]+/).map((s) => s.trim()).filter(Boolean);
}

export function parseQuotaInput(text: string, kind: QuotaKind): { value: number | null; error: boolean } {
  const trimmed = text.trim();
  if (!trimmed) {
    return { value: null, error: false };
  }

  if (kind === "int") {
    if (!/^\d+$/.test(trimmed)) {
      return { value: null, error: true };
    }
    const value = Number(trimmed);
    return Number.isSafeInteger(value)
      ? { value, error: false }
      : { value: null, error: true };
  }

  if (!/^\d+(?:\.\d+)?$/.test(trimmed)) {
    return { value: null, error: true };
  }
  const value = Number(trimmed);
  return Number.isFinite(value) ? { value, error: false } : { value: null, error: true };
}

export function tierLabelKey(tier: string): MessageKey | null {
  if (tier === "production" || tier === "prod") return "workspaces.tier.production";
  if (tier === "staging") return "workspaces.tier.staging";
  if (tier === "development" || tier === "dev") return "workspaces.tier.development";
  return null;
}
