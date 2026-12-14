import { useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 压缩对话框：目标文件名按所选格式自动补扩展名。 */
export function CompressDialog({ defaultName, busy, onSubmit, onClose }: {
  defaultName: string;
  busy: boolean;
  onSubmit: (destination: string, format: "tar.gz" | "zip") => void;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const [name, setName] = useState(defaultName);
  const [format, setFormat] = useState<"tar.gz" | "zip">("tar.gz");

  const trimmed = name.trim();
  const destination = withExtension(trimmed, format);

  return (
    <Modal
      title={t("servers.files.compressTitle")}
      onClose={busy ? () => undefined : onClose}
      footer={(
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={busy}
            disabled={trimmed.length === 0}
            onClick={() => onSubmit(destination, format)}
          >
            {t("servers.files.compressAction")}
          </Button>
        </>
      )}
    >
      <div className="f-stack">
        <FormField id="compress-name" label={t("servers.files.compressName")} required>
          <Input value={name} autoFocus onChange={(event) => setName(event.target.value)} />
        </FormField>
        <FormField id="compress-format" label={t("servers.files.compressFormat")}>
          <Select value={format} onChange={(event) => setFormat(event.target.value as "tar.gz" | "zip")}>
            <option value="tar.gz">tar.gz</option>
            <option value="zip">zip</option>
          </Select>
        </FormField>
        <p className="servers-note">{destination}</p>
      </div>
    </Modal>
  );
}

function withExtension(name: string, format: "tar.gz" | "zip"): string {
  const lower = name.toLowerCase();

  if (format === "zip") {
    return lower.endsWith(".zip") ? name : `${name}.zip`;
  }

  return lower.endsWith(".tar.gz") || lower.endsWith(".tgz") ? name : `${name}.tar.gz`;
}
