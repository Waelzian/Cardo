import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginPacksApi } from "@/panel/api";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, Textarea } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

const SAMPLE = `{
  "name": "my-plugin",
  "version": "1.0.0",
  "displayName": "我的插件",
  "positions": ["route"],
  "encryptFields": ["auth.password"],
  "schema": { "type": "object", "properties": {} }
}`;

export function PluginPackImportDialog({
  onClose,
  onSaved,
}: {
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [manifest, setManifest] = useState(SAMPLE);
  const [replace, setReplace] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const importPack = useMutation({
    mutationFn: () => pluginPacksApi.import(manifest, replace),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.imported"));
      onSaved();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  return (
    <Modal
      title={t("gateway.pluginPacks.importTitle")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={importPack.isPending}
            disabled={!manifest.trim()}
            onClick={() => {
              setError(null);
              importPack.mutate();
            }}
          >
            {importPack.isPending ? t("common.saving") : t("gateway.pluginPacks.import")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.pluginPacks.importHint")}</p>
        <Textarea
          className="f-control--code"
          rows={16}
          aria-label={t("gateway.pluginPacks.importTitle")}
          value={manifest}
          onChange={(event) => setManifest(event.target.value)}
        />
        <label className="f-check-option">
          <Checkbox checked={replace} onChange={(event) => setReplace(event.target.checked)} />
          <span>{t("gateway.pluginPacks.replace")}</span>
        </label>
        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
