import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

export type MarkStatus = "active" | "pending" | "disabled" | "retired";

export function StatusMark({
  status,
  label,
}: {
  status: MarkStatus;
  label?: string;
}) {
  const { t } = useI18n();
  const fallback: Record<MarkStatus, MessageKey> = {
    active: "status.active",
    pending: "status.pending",
    disabled: "status.disabled",
    retired: "status.retired",
  };

  return (
    <span className={`status status--${status}`}>
      <i aria-hidden="true" />
      {label ?? t(fallback[status])}
    </span>
  );
}
