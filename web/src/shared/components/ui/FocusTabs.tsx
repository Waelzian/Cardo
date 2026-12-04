import { useRef, type KeyboardEvent } from "react";
import "./FocusControls.css";

export type FocusTabItem<T extends string> = {
  key: T;
  label: string;
  count?: number;
};

/** Roving-tabindex tab list in the focus world. Panels stay page-owned. */
export function FocusTabs<T extends string>({ items, value, onChange, ariaLabel }: {
  items: readonly FocusTabItem<T>[];
  value: T;
  onChange: (value: T) => void;
  ariaLabel?: string;
}) {
  const buttons = useRef(new Map<string, HTMLButtonElement>());

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    const index = items.findIndex((item) => item.key === value);
    let nextIndex: number | null = null;

    if (event.key === "ArrowRight") nextIndex = (index + 1) % items.length;
    else if (event.key === "ArrowLeft") nextIndex = (index - 1 + items.length) % items.length;
    else if (event.key === "Home") nextIndex = 0;
    else if (event.key === "End") nextIndex = items.length - 1;

    if (nextIndex === null) {
      return;
    }

    event.preventDefault();
    const next = items[nextIndex];
    onChange(next.key);
    buttons.current.get(next.key)?.focus();
  }

  return (
    <div className="f-tabs" role="tablist" aria-label={ariaLabel} onKeyDown={onKeyDown}>
      {items.map((item) => (
        <button
          key={item.key}
          ref={(node) => {
            if (node) buttons.current.set(item.key, node);
            else buttons.current.delete(item.key);
          }}
          type="button"
          role="tab"
          aria-selected={value === item.key}
          tabIndex={value === item.key ? 0 : -1}
          onClick={() => onChange(item.key)}
        >
          <span>{item.label}</span>
          {item.count !== undefined && <span className="f-tabs__count">{item.count}</span>}
        </button>
      ))}
    </div>
  );
}
