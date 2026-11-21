import { useI18n } from "@/i18n/I18nProvider";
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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button type="button" className="btn btn-primary" onClick={onConfirm} disabled={busy}>
            {busy ? t("common.saving") : (confirmLabel ?? t("common.confirm"))}
          </button>
        </>
      }
    >
      <p style={{ margin: 0, color: "var(--ink-2)", fontSize: 12 }}>
        {message ?? t("common.irreversible")}
      </p>
    </Modal>
  );
}
