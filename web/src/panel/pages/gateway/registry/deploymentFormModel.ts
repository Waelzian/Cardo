export function isValidDataPlaneUrl(value: string): boolean {
  const text = value.trim();
  if (!text) return true;
  try {
    const url = new URL(text);
    return url.protocol === "http:" || url.protocol === "https:";
  } catch {
    return false;
  }
}

export type ParsedCoordinates = {
  valid: boolean;
  longitude: number | null;
  latitude: number | null;
};

export function parseCoordinates(longitudeText: string, latitudeText: string): ParsedCoordinates {
  const longitudeValue = (() => {
    const text = longitudeText.trim();
    if (!text) return null;
    const value = Number(text);
    return Number.isFinite(value) ? value : null;
  })();
  const latitudeValue = (() => {
    const text = latitudeText.trim();
    if (!text) return null;
    const value = Number(text);
    return Number.isFinite(value) ? value : null;
  })();
  const valid = (
    (longitudeText.trim() === "" && latitudeText.trim() === "")
    || (longitudeValue !== null && latitudeValue !== null
      && longitudeValue >= -180 && longitudeValue <= 180
      && latitudeValue >= -90 && latitudeValue <= 90)
  );

  return { valid, longitude: longitudeValue, latitude: latitudeValue };
}
