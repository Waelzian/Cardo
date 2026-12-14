import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "./Button";
import { Modal } from "./Modal";

type Props = {
  title: string;
  message?: string;
  confirmLabel?: string;
  busy?: boolean;
  onConfirm: () => void;
  onClose: () => void;
};

export function ConfirmDialog({
  title,
  message,
  confirmLabel,
  busy = false,
  onConfirm,
  onClose,
}: Props) {
  const { t } = useI18n();

  return (
    <Modal
      title={title}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={onConfirm} busy={busy}>
            {busy ? t("common.saving") : (confirmLabel ?? t("common.confirm"))}
          </Button>
        </>
      }
    >
      <p className="f-dialog-message">{message ?? t("common.irreversible")}</p>
    </Modal>
  );
}
