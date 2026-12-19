import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "./Button";
import { Modal } from "./Modal";

type Props = {
  title: string;
  message?: string;
  confirmLabel?: string;
  /** 默认按不可逆操作渲染实心危险色按钮；非破坏性确认可传 false。 */
  danger?: boolean;
  busy?: boolean;
  onConfirm: () => void;
  onClose: () => void;
};

export function ConfirmDialog({
  title,
  message,
  confirmLabel,
  danger = true,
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
          <Button variant={danger ? "danger-solid" : "primary"} onClick={onConfirm} busy={busy}>
            {busy ? t("common.saving") : (confirmLabel ?? t("common.confirm"))}
          </Button>
        </>
      }
    >
      <p className="f-dialog-message">{message ?? t("common.irreversible")}</p>
    </Modal>
  );
}
