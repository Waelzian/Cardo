import { cloneElement, type ReactElement } from "react";
import "./ActionWithReason.css";

/** 不可用操作统一包装：按钮 disabled，同时通过可聚焦容器与 title 显示原因码和修复建议。 */
export function ActionWithReason({
  reason,
  children,
}: {
  reason?: string | null;
  children: ReactElement<{ disabled?: boolean }>;
}) {
  if (!reason) {
    return children;
  }

  return (
    <span className="f-action-reason" tabIndex={0} title={reason} aria-label={reason}>
      {cloneElement(children, { disabled: true })}
    </span>
  );
}
