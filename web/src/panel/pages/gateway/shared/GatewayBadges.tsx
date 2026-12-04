import type { ReactNode } from "react";
import type { MarkStatus } from "@/shared/components/ui/StatusMark";
import { StatusBadge } from "@/shared/components/ui/Feedback";

const tones: Record<MarkStatus, "success" | "warning" | "neutral"> = {
  active: "success",
  pending: "warning",
  disabled: "neutral",
  retired: "neutral",
};

/** Gateway status marks rendered with the focus-world status badge. */
export function GatewayStatusBadge({ status, children }: { status: MarkStatus; children: ReactNode }) {
  return <StatusBadge tone={tones[status]}>{children}</StatusBadge>;
}
