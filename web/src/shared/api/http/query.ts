export function queryString(values: Record<string, unknown>): string {
  const params = new URLSearchParams();

  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === "") {
      continue;
    }

    params.set(key, String(value));
  }

  const text = params.toString();
  return text ? `?${text}` : "";
}
