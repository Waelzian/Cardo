export const REQUESTED_WITH = "cardo-console";

export function serverPath(id: string, suffix = ""): string {
  return `/api/servers/${id}${suffix}`;
}

export function createIdempotencyKey(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }

  return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`;
}
