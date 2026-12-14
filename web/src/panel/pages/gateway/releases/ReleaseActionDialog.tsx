import { useState } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";

type Props = {
  title: string;
  description: string;
  noteLabel: string;
  noteHint?: string;
  confirmLabel: string;
  busyLabel: string;
  busy?: boolean;
  onConfirm: (note: string | null) => void;
  onClose: () => void;
};

/** 发布、回退与重试共用：确认文案 + 可选说明（后端限制 500 字）。 */
export function ReleaseActionDialog({
  title,
  description,
  noteLabel,
  noteHint,
  confirmLabel,
  busyLabel,
  busy = false,
  onConfirm,
  onClose,
}: Props) {
  const { t } = useI18n();
  const [note, setNote] = useState("");

  return (
    <Modal
      title={title}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={busy}
            onClick={() => onConfirm(note.trim() ? note.trim() : null)}
          >
            {busy ? busyLabel : confirmLabel}
          </Button>
        </>
      }
    >
      <p className="f-dialog-message">{description}</p>
      <div className="f-stack">
        <FormField id="release-note" label={noteLabel} hint={noteHint}>
          <Textarea
            value={note}
            rows={3}
            maxLength={500}
            onChange={(event) => setNote(event.target.value)}
          />
        </FormField>
      </div>
    </Modal>
  );
}
