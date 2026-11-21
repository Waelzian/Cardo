import type { KeyboardEvent } from "react";

export type TabItem<T extends string> = {
  key: T;
  label: string;
  count?: number;
};

type Props<T extends string> = {
  items: TabItem<T>[];
  value: T;
  onChange: (value: T) => void;
  ariaLabel?: string;
};

export function Tabs<T extends string>({ items, value, onChange, ariaLabel }: Props<T>) {
  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key !== "ArrowRight" && event.key !== "ArrowLeft") {
      return;
    }

    event.preventDefault();
    const current = items.findIndex((item) => item.key === value);
    const offset = event.key === "ArrowRight" ? 1 : items.length - 1;
    const next = items[(current + offset) % items.length];
    onChange(next.key);
    document.getElementById(`tab-${next.key}`)?.focus();
  }

  return (
    <div className="tabs" role="tablist" aria-label={ariaLabel} onKeyDown={onKeyDown}>
      {items.map((item) => (
        <button
          key={item.key}
          id={`tab-${item.key}`}
          type="button"
          role="tab"
          aria-selected={value === item.key}
          tabIndex={value === item.key ? 0 : -1}
          onClick={() => onChange(item.key)}
        >
          {item.label}
          {item.count !== undefined ? <span className="tnum">{item.count}</span> : null}
        </button>
      ))}
    </div>
  );
}
