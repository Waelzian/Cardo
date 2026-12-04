import type { UserStatus } from "@/shared/api/types";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import "./IdentityWorkspace.css";

const tone: Record<UserStatus, "success" | "warning" | "neutral"> = {
  active: "success",
  pending: "warning",
  disabled: "neutral",
};

const key: Record<UserStatus, MessageKey> = {
  active: "status.active",
  pending: "status.pending",
  disabled: "status.disabled",
};

export function UserStatusBadge({ status }: { status: UserStatus }) {
  const { t } = useI18n();
  return <StatusBadge tone={tone[status]}>{t(key[status])}</StatusBadge>;
}
