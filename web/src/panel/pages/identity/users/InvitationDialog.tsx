import { CopyButton } from "@/shared/components/ui/CopyButton";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import type { InvitationNotice } from "./useUserActions";

export function InvitationDialog({
  notice,
  onClose,
}: {
  notice: InvitationNotice;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <Modal
      title={t("users.invitationLink")}
      description={notice.userName}
      onClose={onClose}
      footer={
        <>
          <CopyButton value={notice.info.url} />
          <Button variant="primary" onClick={onClose}>{t("common.close")}</Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-notice">
          {notice.info.emailSent ? t("users.invitationSent") : t("users.invitationNotSentHint")}
        </p>
        <code className="f-code-block">{notice.info.url}</code>
        <dl className="f-meta">
          <div>
            <dt>{t("common.expires")}</dt>
            <dd>{formatDateTime(notice.info.expiresAt, lang)}</dd>
          </div>
          <div>
            <dt>{t("auth.email")}</dt>
            <dd>{notice.info.emailSent ? t("users.invitationSent") : "—"}</dd>
          </div>
        </dl>
      </div>
    </Modal>
  );
}
