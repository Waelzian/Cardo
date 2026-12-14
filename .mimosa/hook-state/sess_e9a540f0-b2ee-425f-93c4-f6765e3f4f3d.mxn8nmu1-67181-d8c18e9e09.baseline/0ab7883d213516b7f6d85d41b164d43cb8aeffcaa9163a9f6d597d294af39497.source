const FOCUSABLE_SELECTOR = [
  "a[href]",
  "button:not([disabled])",
  "input:not([disabled]):not([type='hidden'])",
  "select:not([disabled])",
  "textarea:not([disabled])",
  "[tabindex]:not([tabindex='-1'])",
].join(",");

// React applies autoFocus while committing, before passive effects run, so the
// trigger must be remembered from focus events rather than read in the effect.
let lastFocusedElement: HTMLElement | null = null;

if (typeof document !== "undefined") {
  document.addEventListener(
    "focusin",
    (event) => {
      if (
        event.target instanceof HTMLElement
        && event.target !== document.body
        && event.target !== document.documentElement
      ) {
        lastFocusedElement = event.target;
      }
    },
    true,
  );
}

/**
 * The element to return focus to when a dialog closes. At render time the
 * trigger still holds focus; when it went away first (disabled while a request
 * runs), fall back to the last element that had focus.
 */
export function currentRestoreTarget(): HTMLElement | null {
  const active = document.activeElement;

  if (
    active instanceof HTMLElement
    && active !== document.body
    && active !== document.documentElement
    && active.isConnected
  ) {
    return active;
  }

  return lastFocusedElement;
}

/**
 * Return focus to the trigger. The trigger can still be disabled at unmount
 * time (a save button re-enables after its request settles), so retry briefly
 * while the user has not focused anything else.
 */
export function restoreFocus(target: HTMLElement | null, attempts = 6) {
  if (!target) {
    return;
  }

  const attempt = (remaining: number) => {
    if (!target.isConnected) {
      return;
    }

    const active = document.activeElement;
    if (active && active !== target && active !== document.body && active !== document.documentElement) {
      return;
    }

    target.focus({ preventScroll: true });

    if (document.activeElement === target || remaining <= 0) {
      return;
    }

    window.setTimeout(() => attempt(remaining - 1), 40);
  };

  attempt(attempts);
}

export function focusableWithin(root: HTMLElement): HTMLElement[] {
  return Array.from(root.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR)).filter(
    (element) => element.getClientRects().length > 0,
  );
}
