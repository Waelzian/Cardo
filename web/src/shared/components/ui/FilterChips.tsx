import type { ReactNode } from "react";
import "./FilterChips.css";

export type FilterChipItem<T extends string> = {
  value: T;
  label: ReactNode;
  count?: number;
};

/** 统一的分段筛选控件：筛选状态用 aria-pressed 表达，移动端可横向滚动。 */
export function FilterChips<T extends string>({
  items,
  value,
  onChange,
  ariaLabel,
  size = "default",
}: {
  items: readonly FilterChipItem<T>[];
  value: T;
  onChange: (value: T) => void;
  ariaLabel: string;
  size?: "default" | "small";
}) {
  return (
    <div
      className={`f-filter-chips${size === "small" ? " f-filter-chips--small" : ""}`}
      role="group"
      aria-label={ariaLabel}
    >
      {items.map((item) => (
        <button
          key={item.value}
          type="button"
          className="f-filter-chip"
          aria-pressed={item.value === value}
          onClick={() => onChange(item.value)}
        >
          <span>{item.label}</span>
          {typeof item.count === "number" ? <em>{item.count}</em> : null}
        </button>
      ))}
    </div>
  );
}
