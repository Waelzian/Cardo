import { useSyncExternalStore } from "react";

export type Theme = "day" | "night";

const STORAGE_KEY = "cardo.theme";
const listeners = new Set<() => void>();
let current: Theme | null = null;

function isTheme(value: string | null): value is Theme {
  return value === "day" || value === "night";
}

export function readStoredTheme(): Theme {
  try {
    const value = window.localStorage.getItem(STORAGE_KEY);
    return isTheme(value) ? value : "day";
  } catch {
    return "day";
  }
}

export function applyTheme(theme: Theme) {
  current = theme;
  const root = document.documentElement;
  root.dataset.theme = theme;
  root.style.colorScheme = theme === "night" ? "dark" : "light";

  const meta = document.querySelector('meta[name="theme-color"]');
  if (meta) {
    meta.setAttribute("content", theme === "night" ? "#09101C" : "#F5F7FA");
  }

  for (const listener of listeners) {
    listener();
  }
}

export function getTheme(): Theme {
  return current ?? readStoredTheme();
}

export function setTheme(theme: Theme) {
  try {
    window.localStorage.setItem(STORAGE_KEY, theme);
  } catch {
    // Private contexts may reject storage; the in-memory theme still applies.
  }

  applyTheme(theme);
}

export function toggleTheme() {
  setTheme(getTheme() === "day" ? "night" : "day");
}

export function subscribeTheme(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function initTheme() {
  applyTheme(readStoredTheme());

  window.addEventListener("storage", (event) => {
    if (event.key === STORAGE_KEY && isTheme(event.newValue)) {
      applyTheme(event.newValue);
    }
  });
}

export function useTheme(): Theme {
  return useSyncExternalStore(subscribeTheme, getTheme, () => "day");
}
