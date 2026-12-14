import { Button } from "@/shared/components/ui/Button";
import { CopyButton } from "@/shared/components/ui/CopyButton";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
          <Button variant="primary" onClick={onClose}>{t("common.close")}</Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-notice">{t("clients.secretHint")}</p>
        <code className="f-code-block">{secret}</code>
      </div>
    </Modal>
  );
}
