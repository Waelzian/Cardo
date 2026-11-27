import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginOverridesApi } from "@/api";
import type { PluginOverride } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

const POSITIONS = ["route", "global", "consumer_group", "stream"] as const;

export function PluginOverrideDialog({
  deploymentId,
  plugin,
  current,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  plugin: string;
  current: PluginOverride | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [enabled, setEnabled] = useState(current?.enabled ?? true);
  const [displayName, setDisplayName] = useState(current?.displayName ?? "");
  const [category, setCategory] = useState(current?.category ?? "");
  const [inheritPositions, setInheritPositions] = useState(current?.positions == null);
  const [positions, setPositions] = useState<string[]>(current?.positions ?? []);
  const [uiSchema, setUiSchema] = useState(current?.uiSchema ?? "");
  const [encryptFields, setEncryptFields] = useState((current?.encryptFields ?? []).join(", "));
  const [trusted, setTrusted] = useState(current?.trusted ?? false);
  const [notes, setNotes] = useState(current?.notes ?? "");
  const [error, setError] = useState<string | null>(null);

  const save = useMutation({
    mutationFn: () =>
      pluginOverridesApi.upsert(deploymentId, plugin, {
        enabled,
        displayName: displayName.trim() || null,
        category: category.trim() || null,
        positions: inheritPositions ? null : positions,
        uiSchema: uiSchema.trim() || null,
        encryptFields: encryptFields.split(",").map((item) => item.trim()).filter(Boolean),
        trusted,
        notes: notes.trim() || null,
        version: current?.version ?? null,
      }),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.overrideSaved"));
      onSaved();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const togglePosition = (position: string) =>
    setPositions((values) =>
      values.includes(position)
        ? values.filter((item) => item !== position)
        : [...values, position],
    );

  return (
    <Modal
      title={t("gateway.pluginPacks.overrideTitle", { name: plugin })}
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            disabled={save.isPending}
            onClick={() => {
              setError(null);
              save.mutate();
            }}
          >
            {save.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field label={t("gateway.pluginPacks.overrideDisplayName")} htmlFor="override-display">
          <div className="field">
            <input id="override-display" value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
          </div>
        </Field>
        <Field label={t("gateway.pluginPacks.category")} htmlFor="override-category">
          <div className="field">
            <input id="override-category" value={category} onChange={(event) => setCategory(event.target.value)} />
          </div>
        </Field>
      </div>

      <div className="field field--inline">
        <label className="checkbox">
          <input type="checkbox" checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
          {t("gateway.pluginPacks.overrideEnabled")}
        </label>
        <label className="checkbox">
          <input type="checkbox" checked={trusted} onChange={(event) => setTrusted(event.target.checked)} />
          {t("gateway.pluginPacks.overrideTrusted")}
        </label>
        <label className="checkbox">
          <input
            type="checkbox"
            checked={inheritPositions}
            onChange={(event) => setInheritPositions(event.target.checked)}
          />
          {t("gateway.pluginPacks.overrideInheritPositions")}
        </label>
      </div>

      {!inheritPositions ? (
        <div className="field field--inline">
          {POSITIONS.map((position) => (
            <label key={position} className="checkbox">
              <input
                type="checkbox"
                checked={positions.includes(position)}
                onChange={() => togglePosition(position)}
              />
              {t(`gateway.pluginPacks.position.${position}`)}
            </label>
          ))}
        </div>
      ) : null}

      <Field label={t("gateway.pluginPacks.encryptFields")} htmlFor="override-encrypt" hint={t("gateway.pluginPacks.encryptHint")}>
        <div className="field">
          <input id="override-encrypt" value={encryptFields} onChange={(event) => setEncryptFields(event.target.value)} />
        </div>
      </Field>

      <Field label={t("gateway.pluginPacks.uiSchema")} htmlFor="override-ui">
        <div className="field">
          <textarea id="override-ui" rows={5} className="tnum" value={uiSchema} onChange={(event) => setUiSchema(event.target.value)} />
        </div>
      </Field>

      <Field label={t("gateway.pluginPacks.notes")} htmlFor="override-notes">
        <div className="field">
          <textarea id="override-notes" rows={2} value={notes} onChange={(event) => setNotes(event.target.value)} />
        </div>
      </Field>

      {error ? <p className="notice notice--error">{error}</p> : null}
    </Modal>
  );
}
