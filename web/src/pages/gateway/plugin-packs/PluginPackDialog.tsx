import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginPacksApi } from "@/api";
import type { PluginPack } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

const POSITIONS = ["route", "global", "consumer_group", "stream"] as const;

export function PluginPackDialog({
  pack,
  onClose,
  onSaved,
}: {
  pack: PluginPack | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const editing = Boolean(pack);
  const [name, setName] = useState(pack?.name ?? "");
  const [displayName, setDisplayName] = useState(pack?.displayName ?? "");
  const [packageVersion, setPackageVersion] = useState(pack?.packageVersion ?? "");
  const [category, setCategory] = useState(pack?.category ?? "");
  const [description, setDescription] = useState(pack?.description ?? "");
  const [versionRange, setVersionRange] = useState(pack?.versionRange ?? "");
  const [docsUrl, setDocsUrl] = useState(pack?.docsUrl ?? "");
  const [schema, setSchema] = useState(pack?.schema ?? '{\n  "type": "object",\n  "properties": {}\n}');
  const [metadataSchema, setMetadataSchema] = useState(pack?.metadataSchema ?? "");
  const [uiSchema, setUiSchema] = useState(pack?.uiSchema ?? "");
  const [positions, setPositions] = useState<string[]>(pack?.positions ?? ["route"]);
  const [encryptFields, setEncryptFields] = useState((pack?.encryptFields ?? []).join(", "));
  const [status, setStatus] = useState(pack?.status ?? "active");
  const [error, setError] = useState<string | null>(null);

  const save = useMutation({
    mutationFn: () => {
      const payload = {
        name: name.trim(),
        displayName: displayName.trim(),
        packageVersion: packageVersion.trim(),
        category: category.trim() || null,
        description: description.trim() || null,
        versionRange: versionRange.trim() || null,
        docsUrl: docsUrl.trim() || null,
        schema,
        metadataSchema: metadataSchema.trim() || null,
        uiSchema: uiSchema.trim() || null,
        positions,
        encryptFields: encryptFields.split(",").map((item) => item.trim()).filter(Boolean),
        status,
        version: pack?.version ?? null,
      };

      return pack ? pluginPacksApi.update(pack.id, payload) : pluginPacksApi.create(payload);
    },
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.saved"));
      onSaved();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const togglePosition = (position: string) =>
    setPositions((current) =>
      current.includes(position)
        ? current.filter((item) => item !== position)
        : [...current, position],
    );

  return (
    <Modal
      title={t(editing ? "gateway.pluginPacks.editTitle" : "gateway.pluginPacks.createTitle")}
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            disabled={save.isPending || !name.trim() || !displayName.trim() || !packageVersion.trim() || positions.length === 0}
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
        <Field label={t("gateway.pluginPacks.name")} htmlFor="pack-name">
          <div className="field">
            <input id="pack-name" value={name} disabled={editing} onChange={(event) => setName(event.target.value)} />
          </div>
        </Field>
        <Field label={t("gateway.pluginPacks.displayName")} htmlFor="pack-display">
          <div className="field">
            <input id="pack-display" value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
          </div>
        </Field>
        <Field label={t("gateway.pluginPacks.packageVersion")} htmlFor="pack-version">
          <div className="field">
            <input id="pack-version" value={packageVersion} onChange={(event) => setPackageVersion(event.target.value)} />
          </div>
        </Field>
        <Field label={t("gateway.pluginPacks.category")} htmlFor="pack-category">
          <div className="field">
            <input id="pack-category" value={category} onChange={(event) => setCategory(event.target.value)} />
          </div>
        </Field>
        <Field label={t("gateway.pluginPacks.versionRange")} htmlFor="pack-range">
          <div className="field">
            <input id="pack-range" value={versionRange} onChange={(event) => setVersionRange(event.target.value)} />
          </div>
        </Field>
        <Field label={t("gateway.pluginPacks.docsUrl")} htmlFor="pack-docs">
          <div className="field">
            <input id="pack-docs" value={docsUrl} onChange={(event) => setDocsUrl(event.target.value)} />
          </div>
        </Field>
      </div>

      <Field label={t("gateway.pluginPacks.description")} htmlFor="pack-description">
        <div className="field">
          <textarea id="pack-description" rows={2} value={description} onChange={(event) => setDescription(event.target.value)} />
        </div>
      </Field>

      <Field label={t("gateway.pluginPacks.positions")}>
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
      </Field>

      <Field label={t("gateway.pluginPacks.encryptFields")} htmlFor="pack-encrypt" hint={t("gateway.pluginPacks.encryptHint")}>
        <div className="field">
          <input id="pack-encrypt" value={encryptFields} onChange={(event) => setEncryptFields(event.target.value)} />
        </div>
      </Field>

      <Field label={t("gateway.pluginPacks.schema")} htmlFor="pack-schema">
        <div className="field">
          <textarea id="pack-schema" rows={8} className="tnum" value={schema} onChange={(event) => setSchema(event.target.value)} />
        </div>
      </Field>

      <Field label={t("gateway.pluginPacks.metadataSchema")} htmlFor="pack-metadata">
        <div className="field">
          <textarea id="pack-metadata" rows={5} className="tnum" value={metadataSchema} onChange={(event) => setMetadataSchema(event.target.value)} />
        </div>
      </Field>

      <Field label={t("gateway.pluginPacks.uiSchema")} htmlFor="pack-ui">
        <div className="field">
          <textarea id="pack-ui" rows={4} className="tnum" value={uiSchema} onChange={(event) => setUiSchema(event.target.value)} />
        </div>
      </Field>

      <Field label={t("gateway.pluginPacks.status")} htmlFor="pack-status">
        <div className="field">
          <select id="pack-status" value={status} onChange={(event) => setStatus(event.target.value)}>
            <option value="active">{t("gateway.pluginPacks.active")}</option>
            <option value="disabled">{t("gateway.pluginPacks.disabled")}</option>
          </select>
        </div>
      </Field>

      {error ? <p className="notice notice--error">{error}</p> : null}
    </Modal>
  );
}
