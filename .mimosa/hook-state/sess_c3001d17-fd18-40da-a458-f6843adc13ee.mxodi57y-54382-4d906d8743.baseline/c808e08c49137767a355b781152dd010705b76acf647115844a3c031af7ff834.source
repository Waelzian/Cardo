import { useRef, type KeyboardEvent } from "react";
import { useSlidingIndicator } from "@/shared/hooks/useSlidingIndicator";
import "./FocusControls.css";

export type FocusTabItem<T extends string> = {
  key: T;
  label: string;
  count?: number;
};

/** 下划线两端各留的空隙，与页签内边距一致。 */
const INDICATOR_INSET = 8;

/** Roving-tabindex tab list in the focus world. Panels stay page-owned. */
export function FocusTabs<T extends string>({ items, value, onChange, ariaLabel }: {
  items: readonly FocusTabItem<T>[];
  value: T;
  onChange: (value: T) => void;
  ariaLabel?: string;
}) {
  const buttons = useRef(new Map<string, HTMLButtonElement>());
  const list = useRef<HTMLDivElement>(null);
  const indicator = useSlidingIndicator(list, `[data-tab="${value}"]`, [items, value], { inset: INDICATOR_INSET });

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
    <div className="f-tabs" role="tablist" aria-label={ariaLabel} onKeyDown={onKeyDown} ref={list}>
      {items.map((item) => (
        <button
          key={item.key}
          data-tab={item.key}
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
      {indicator ? <span className="f-tabs__indicator" aria-hidden="true" style={indicator.underline} /> : null}
    </div>
  );
}
