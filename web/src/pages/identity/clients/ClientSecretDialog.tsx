import { CopyButton } from "@/components/ui/CopyButton";
import { Modal } from "@/components/ui/Modal";
import { useI18n } from "@/i18n/I18nProvider";

type Props = {
  clientName: string;
  secret: string;
  onClose: () => void;
};

export function ClientSecretDialog({ clientName, secret, onClose }: Props) {
  const { t } = useI18n();

  return (
    <Modal
      title={t("clients.secretCreated")}
      description={clientName}
      onClose={onClose}
      footer={
        <>
          <CopyButton value={secret} />
          <button type="button" className="btn btn-primary" onClick={onClose}>
            {t("common.close")}
          </button>
        </>
      }
    >
      <div className="stack">
        <div className="notice">{t("clients.secretHint")}</div>
        <div className="copy-row">
          <code>{secret}</code>
        </div>
      </div>
    </Modal>
  );
}
