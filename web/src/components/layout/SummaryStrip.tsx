import type { ReactNode } from "react";

export type SummaryItem = {
  label: string;
  value: ReactNode;
  suffix?: ReactNode;
};

export function SummaryStrip({ items }: { items: SummaryItem[] }) {
  return (
    <div className="summary">
      {items.map((item) => (
        <div key={item.label}>
          <span>{item.label}</span>
          <b>
            {item.value}
            {item.suffix ? <em>{item.suffix}</em> : null}
          </b>
        </div>
      ))}
    </div>
  );
}
