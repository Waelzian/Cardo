import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginPacksApi } from "@/panel/api";
import type { PluginPack } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import {
  Checkbox,
  CheckboxGroup,
  FormField,
  Input,
  Select,
  Textarea,
} from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={save.isPending}
            disabled={!name.trim() || !displayName.trim() || !packageVersion.trim() || positions.length === 0}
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
          <FormField id="pack-name" label={t("gateway.pluginPacks.name")}>
            <Input
              value={name}
              disabled={editing}
              onChange={(event) => setName(event.target.value)}
              maxLength={64}
            />
          </FormField>
          <FormField id="pack-display" label={t("gateway.pluginPacks.displayName")}>
            <Input value={displayName} onChange={(event) => setDisplayName(event.target.value)} maxLength={128} />
          </FormField>
          <FormField id="pack-version" label={t("gateway.pluginPacks.packageVersion")}>
            <Input value={packageVersion} onChange={(event) => setPackageVersion(event.target.value)} />
          </FormField>
          <FormField id="pack-category" label={t("gateway.pluginPacks.category")}>
            <Input value={category} onChange={(event) => setCategory(event.target.value)} />
          </FormField>
          <FormField id="pack-range" label={t("gateway.pluginPacks.versionRange")}>
            <Input value={versionRange} onChange={(event) => setVersionRange(event.target.value)} />
          </FormField>
          <FormField id="pack-docs" label={t("gateway.pluginPacks.docsUrl")}>
            <Input value={docsUrl} onChange={(event) => setDocsUrl(event.target.value)} />
          </FormField>
          <FormField id="pack-description" label={t("gateway.pluginPacks.description")} className="f-span-2">
            <Textarea
              rows={2}
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </FormField>
        </div>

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

        <FormField
          id="pack-encrypt"
          label={t("gateway.pluginPacks.encryptFields")}
          hint={t("gateway.pluginPacks.encryptHint")}
        >
          <Input value={encryptFields} onChange={(event) => setEncryptFields(event.target.value)} />
        </FormField>

        <FormField id="pack-schema" label={t("gateway.pluginPacks.schema")}>
          <Textarea
            className="f-control--code"
            rows={8}
            value={schema}
            onChange={(event) => setSchema(event.target.value)}
          />
        </FormField>

        <FormField id="pack-metadata" label={t("gateway.pluginPacks.metadataSchema")}>
          <Textarea
            className="f-control--code"
            rows={5}
            value={metadataSchema}
            onChange={(event) => setMetadataSchema(event.target.value)}
          />
        </FormField>

        <FormField id="pack-ui" label={t("gateway.pluginPacks.uiSchema")}>
          <Textarea
            className="f-control--code"
            rows={4}
            value={uiSchema}
            onChange={(event) => setUiSchema(event.target.value)}
          />
        </FormField>

        <FormField id="pack-status" label={t("gateway.pluginPacks.status")}>
          <Select value={status} onChange={(event) => setStatus(event.target.value)}>
            <option value="active">{t("gateway.pluginPacks.active")}</option>
            <option value="disabled">{t("gateway.pluginPacks.disabled")}</option>
          </Select>
        </FormField>

        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
