import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginPacksApi } from "@/api";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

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
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            disabled={importPack.isPending || !manifest.trim()}
            onClick={() => {
              setError(null);
              importPack.mutate();
            }}
          >
            {importPack.isPending ? t("common.saving") : t("gateway.pluginPacks.import")}
          </button>
        </>
      }
    >
      <p className="hint">{t("gateway.pluginPacks.importHint")}</p>
      <div className="field">
        <textarea
          rows={16}
          className="tnum"
          value={manifest}
          onChange={(event) => setManifest(event.target.value)}
        />
      </div>
      <label className="checkbox">
        <input type="checkbox" checked={replace} onChange={(event) => setReplace(event.target.checked)} />
        {t("gateway.pluginPacks.replace")}
      </label>
      {error ? <p className="notice notice--error">{error}</p> : null}
    </Modal>
  );
}
