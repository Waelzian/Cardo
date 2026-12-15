import type { ReactNode } from "react";
import { CountUp } from "@/shared/components/ui/CountUp";
import "./FocusWorkspace.css";

export type SummaryItem = { label: string; value: ReactNode };

type SummaryProps = {
  items: readonly SummaryItem[];
  /** 读数归属的页面标识：同一页面内按「标识 + 标签」记住哪些读数已经滚动过。 */
  name?: string;
  "aria-label"?: string;
};

/** 摘要条：标签 + 读数。数值读数首次出现时从 0 滚到目标值，之后变化时闪一次颜色。 */
export function Summary({ items, name = "", "aria-label": ariaLabel }: SummaryProps) {
  return (
    <dl className="f-summary" aria-label={ariaLabel}>
      {items.map((item) => (
        <div key={item.label}>
          <dt>{item.label}</dt>
          <dd>
            {typeof item.value === "number"
              ? <CountUp value={item.value} name={name ? `${name}:${item.label}` : item.label} />
              : item.value}
          </dd>
        </div>
      ))}
    </dl>
  );
}
