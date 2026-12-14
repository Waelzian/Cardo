/** Only same-origin paths are allowed as a post-login target. */
export function safeReturnUrl(value: string | null): string | null {
  if (!value || !value.startsWith("/") || value.startsWith("//") || value.startsWith("/\\")) {
    return null;
  }

  if (/[\u0000-\u001F\u007F]/.test(value)) {
    return null;
  }

  try {
    const url = new URL(value, window.location.origin);
    if (url.origin !== window.location.origin) {
      return null;
    }

    if (url.pathname.startsWith("//") || url.pathname.startsWith("/\\")) {
      return null;
    }

    return url.pathname + url.search + url.hash;
  } catch {
    return null;
  }
}
