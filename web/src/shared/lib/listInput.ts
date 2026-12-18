export function splitListInput(value: string): string[] {
  return value
    .split(/[\s,，]+/u)
    .map((item) => item.trim())
    .filter(Boolean);
}

export function parseClientDepth(value: string, fallback = 1): number {
  const parsed = Number.parseInt(value, 10);
  if (Number.isNaN(parsed)) {
    return fallback;
  }
  return Math.min(16, Math.max(0, parsed));
}

export function isValidCustomAcmeDirectory(value: string): boolean {
  const text = value.trim();
  if (!text || text.length > 255) {
    return false;
  }

  try {
    const url = new URL(text);
    if (url.username || url.password || url.hash) {
      return false;
    }
    if (url.protocol === "https:") {
      return Boolean(url.hostname);
    }
    if (url.protocol !== "http:") {
      return false;
    }
    const host = url.hostname.toLowerCase();
    if (
      host === "localhost"
      || host.endsWith(".localhost")
      || host.endsWith(".local")
      || host.endsWith(".internal")
      || !host.includes(".")
    ) {
      return true;
    }
    return /^(10\.|127\.|169\.254\.|172\.(1[6-9]|2\d|3[01])\.|192\.168\.)/.test(host)
      || host === "::1"
      || host.startsWith("[");
  } catch {
    return false;
  }
}
