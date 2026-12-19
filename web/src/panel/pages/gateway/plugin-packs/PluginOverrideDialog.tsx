import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginOverridesApi } from "@/panel/api";
import type { PluginOverride } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, CheckboxGroup, FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={save.isPending}
            onClick={() => {
              setError(null);
              save.mutate();
            }}
          >
            {save.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <div className="f-form-grid">
          <FormField id="override-display" label={t("gateway.pluginPacks.overrideDisplayName")}>
            <Input value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
          </FormField>
          <FormField id="override-category" label={t("gateway.pluginPacks.category")}>
            <Input value={category} onChange={(event) => setCategory(event.target.value)} />
          </FormField>
        </div>

        <div className="f-check-options">
          <label className="f-check-option">
            <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
            <span>{t("gateway.pluginPacks.overrideEnabled")}</span>
          </label>
          <label className="f-check-option">
            <Checkbox checked={trusted} onChange={(event) => setTrusted(event.target.checked)} />
            <span>{t("gateway.pluginPacks.overrideTrusted")}</span>
          </label>
          <label className="f-check-option">
            <Checkbox
              checked={inheritPositions}
              onChange={(event) => setInheritPositions(event.target.checked)}
            />
            <span>{t("gateway.pluginPacks.overrideInheritPositions")}</span>
          </label>
        </div>

        {!inheritPositions ? (
          <CheckboxGroup legend={t("gateway.pluginPacks.positions")}>
            {POSITIONS.map((position) => (
              <label className="f-check-option" key={position}>
                <Checkbox
                  checked={positions.includes(position)}
                  onChange={() => togglePosition(position)}
                />
                <span>{t(`gateway.pluginPacks.position.${position}`)}</span>
              </label>
            ))}
          </CheckboxGroup>
        ) : null}

        <FormField
          id="override-encrypt"
          label={t("gateway.pluginPacks.encryptFields")}
          hint={t("gateway.pluginPacks.encryptHint")}
        >
          <Input value={encryptFields} onChange={(event) => setEncryptFields(event.target.value)} />
        </FormField>

        <FormField id="override-ui" label={t("gateway.pluginPacks.uiSchema")}>
          <Textarea
            className="f-control--code"
            rows={5}
            value={uiSchema}
            onChange={(event) => setUiSchema(event.target.value)}
          />
        </FormField>

        <FormField id="override-notes" label={t("gateway.pluginPacks.notes")}>
          <Textarea rows={2} value={notes} onChange={(event) => setNotes(event.target.value)} />
        </FormField>

        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
