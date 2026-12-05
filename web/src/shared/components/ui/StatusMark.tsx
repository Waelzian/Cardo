import { StatusBadge, type StatusBadgeProps } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

export type MarkStatus = "active" | "pending" | "disabled" | "retired" | "failed";

const TONES: Record<MarkStatus, StatusBadgeProps["tone"]> = {
  active: "success",
  pending: "warning",
  disabled: "neutral",
  retired: "neutral",
  failed: "danger",
};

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
    failed: "status.failed",
  };

  return <StatusBadge tone={TONES[status]}>{label ?? t(fallback[status])}</StatusBadge>;
}
