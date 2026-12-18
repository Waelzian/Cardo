import { useEffect, useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

function isAbsolutePath(value: string): boolean {
  return value.startsWith("/") || /^[A-Za-z]:[/\\]/.test(value) || value.startsWith("\\\\");
}

export function FilePromptDialog({
  title,
  initial = "",
  hint,
  placeholder,
  requireAbsolute = false,
  busy,
  onSubmit,
  onClose,
}: {
  title: string;
  initial?: string;
  hint?: string;
  placeholder?: string;
  requireAbsolute?: boolean;
  busy: boolean;
  onSubmit: (value: string) => void;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const [value, setValue] = useState(initial);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setValue(initial);
    setError(null);
  }, [initial]);

  const trimmed = value.trim();

  function submit() {
    if (busy || !trimmed) {
      return;
    }
    if (requireAbsolute && !isAbsolutePath(trimmed)) {
      setError(t("servers.files.pathMustBeAbsolute"));
      return;
    }
    setError(null);
    onSubmit(trimmed);
  }

  return (
    <Modal
      title={title}
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={busy}
            disabled={!trimmed || busy}
            onClick={submit}
          >
            {busy ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <FormField
        id="server-file-name"
        label={t("servers.files.nameLabel")}
        required
        hint={hint}
        error={error}
      >
        <Input
          value={value}
          autoFocus
          disabled={busy}
          placeholder={placeholder}
          onChange={(event) => {
            setValue(event.target.value);
            if (error) {
              setError(null);
            }
          }}
          onKeyDown={(event) => {
            if (event.key === "Enter" && trimmed && !busy) {
              event.preventDefault();
              submit();
            }
          }}
        />
      </FormField>
    </Modal>
  );
}
