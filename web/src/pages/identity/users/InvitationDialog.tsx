import { CopyButton } from "@/components/ui/CopyButton";
import { Modal } from "@/components/ui/Modal";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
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
          <button type="button" className="btn btn-primary" onClick={onClose}>
            {t("common.close")}
          </button>
        </>
      }
    >
      <div className="stack">
        <div className="notice">
          {notice.info.emailSent
            ? t("users.invitationSent")
            : t("users.invitationNotSentHint")}
        </div>
        <div className="copy-row">
          <code>{notice.info.url}</code>
        </div>
        <dl className="meta-grid">
          <div>
            <dt>{t("common.expires")}</dt>
            <dd className="tnum">{formatDateTime(notice.info.expiresAt, lang)}</dd>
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
