import { useI18n } from "@/i18n/I18nProvider";
import type { UserStatus } from "@/data/users";
import "./StatusMark.css";

export function StatusMark({ status }: { status: UserStatus }) {
  const { t } = useI18n();

  return (
    <span className={`status status--${status}`}>
      <i aria-hidden="true" />
      {t(`status.${status}`)}
    </span>
  );
}
