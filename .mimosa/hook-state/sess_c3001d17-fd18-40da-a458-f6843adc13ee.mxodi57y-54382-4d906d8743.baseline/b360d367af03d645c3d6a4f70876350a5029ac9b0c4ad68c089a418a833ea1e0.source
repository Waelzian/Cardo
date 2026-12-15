import { useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 权限位按八进制输入（0644），提交时转成十进制。 */
export function ChmodDialog({ busy, onSubmit, onClose }: {
  busy: boolean;
  onSubmit: (mode: number, recursive: boolean) => void;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const [mode, setMode] = useState("0644");
  const [recursive, setRecursive] = useState(false);

  const digits = mode.trim().replace(/^0o/i, "");
  const parsed = /^[0-7]{3,4}$/.test(digits) ? parseInt(digits, 8) : null;

  return (
    <Modal
      title={t("servers.files.chmodTitle")}
      onClose={busy ? () => undefined : onClose}
      footer={(
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={busy}
            disabled={parsed === null}
            onClick={() => parsed !== null && onSubmit(parsed, recursive)}
          >
            {t("servers.files.chmodApply")}
          </Button>
        </>
      )}
    >
      <div className="f-stack">
        <FormField
          id="chmod-mode"
          label={t("servers.files.chmodLabel")}
          hint={t("servers.files.chmodHint")}
          error={parsed === null ? t("servers.files.chmodInvalid") : undefined}
        >
          <Input
            value={mode}
            autoFocus
            className="servers-mono"
            onChange={(event) => setMode(event.target.value)}
          />
        </FormField>
        <label className="servers-check-row">
          <Checkbox checked={recursive} onChange={(event) => setRecursive(event.target.checked)} />
          {t("servers.files.chmodRecursive")}
        </label>
      </div>
    </Modal>
  );
}
