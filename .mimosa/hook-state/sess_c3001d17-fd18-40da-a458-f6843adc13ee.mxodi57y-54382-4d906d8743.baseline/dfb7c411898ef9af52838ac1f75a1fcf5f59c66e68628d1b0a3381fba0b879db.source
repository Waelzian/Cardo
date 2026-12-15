import { useEffect, useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function FilePromptDialog({ title, initial = "", busy, onSubmit, onClose }: {
  title: string;
  initial?: string;
  busy: boolean;
  onSubmit: (value: string) => void;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const [value, setValue] = useState(initial);

  useEffect(() => setValue(initial), [initial]);

  const trimmed = value.trim();

  return (
    <Modal
      title={title}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} disabled={!trimmed} onClick={() => onSubmit(trimmed)}>
            {busy ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <FormField id="server-file-name" label={t("servers.files.nameLabel")} required>
        <Input
          value={value}
          autoFocus
          onChange={(event) => setValue(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === "Enter" && trimmed) {
              event.preventDefault();
              onSubmit(trimmed);
            }
          }}
        />
      </FormField>
    </Modal>
  );
}
