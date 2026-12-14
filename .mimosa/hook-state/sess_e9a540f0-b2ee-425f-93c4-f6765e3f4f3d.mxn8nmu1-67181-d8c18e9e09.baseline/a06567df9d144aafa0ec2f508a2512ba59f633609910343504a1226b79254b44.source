import type { ReactNode } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FieldFrame, Input, Select } from "@/shared/components/ui/FormControls";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { JsonTextInput } from "./JsonTextInput";
import { PluginHint } from "./PluginHint";
import {
  deref,
  enumValues,
  itemKind,
  type JsonSchemaProperty,
  type PluginJsonSchema,
} from "./pluginSchema";
import { usePluginCopy } from "./usePluginCopy";
import "./PluginWorkbench.css";

export type ObjectFieldsRenderer = (props: {
  plugin: string;
  root: PluginJsonSchema;
  schema: JsonSchemaProperty;
  path: string;
  value: Record<string, unknown>;
  onChange: (value: Record<string, unknown>) => void;
  onJsonError?: (message: string | null) => void;
  secrets: Set<string>;
}) => ReactNode;

export function safeId(path: string): string {
  return `schema-${path}`.replaceAll(/[^a-zA-Z0-9_-]/g, "-");
}

export function SchemaArrayField({
  plugin,
  root,
  path,
  name,
  property,
  required,
  value,
  onChange,
  onJsonError,
  secrets,
  renderObjectFields,
}: {
  plugin: string;
  root: PluginJsonSchema;
  path: string;
  name: string;
  property: JsonSchemaProperty;
  required: boolean;
  value: unknown;
  onChange: (value: unknown) => void;
  onJsonError?: (message: string | null) => void;
  secrets: Set<string>;
  renderObjectFields: ObjectFieldsRenderer;
}) {
  const { t } = useI18n();
  const copy = usePluginCopy();
  const items = Array.isArray(value) ? value : [];
  const itemSchema = deref(root, property.items);
  const kind = itemKind(root, property);
  const resolved = copy.fieldLabel(plugin, name);
  const hint = copy.fieldHint(plugin, name, { schema: property.description });
  const hintNode = hint ? <PluginHint hint={hint} /> : undefined;

  if (kind === "json") {
    return (
      <div className="f-plugin-field--full">
        <JsonTextInput
          id={safeId(path)}
          label={resolved.label}
          labelCode={resolved.code ?? undefined}
          hint={hintNode}
          value={value}
          onChange={onChange}
          onError={onJsonError}
        />
      </div>
    );
  }

  const update = (index: number, next: unknown) => {
    const copy = [...items];
    copy[index] = next;
    onChange(copy);
  };

  const remove = (index: number) => onChange(items.filter((_, itemIndex) => itemIndex !== index));

  const append = () => {
    const initial = kind === "object"
      ? {}
      : itemSchema.default ?? (kind === "boolean" ? false : "");
    onChange([...items, initial]);
  };

  return (
    <FieldFrame
      label={resolved.label}
      labelCode={resolved.code ?? undefined}
      hint={hintNode}
      className="f-plugin-field--full"
      trailing={required ? <StatusBadge>{t("common.required")}</StatusBadge> : null}
    >
      <div className="f-plugin-rows">
        {items.map((item, index) => (
          <div className="f-plugin-row" key={`${path}-${index}`}>
            {kind === "object" ? (
              <fieldset className="f-plugin-subgroup f-plugin-subgroup--inline">
                <legend>{t("gateway.plugins.itemLabel", { index: index + 1 })}</legend>
                <div className="f-plugin-form-grid">
                  {renderObjectFields({
                    plugin,
                    root,
                    schema: itemSchema,
                    path: `${path}.${index}`,
                    value: item && typeof item === "object" && !Array.isArray(item)
                      ? (item as Record<string, unknown>)
                      : {},
                    onChange: (next) => update(index, next),
                    onJsonError,
                    secrets,
                  })}
                </div>
              </fieldset>
            ) : (
              <ArrayItemInput
                id={`${safeId(path)}-${index}`}
                label={t("gateway.plugins.itemLabel", { index: index + 1 })}
                schema={itemSchema}
                kind={kind}
                value={item}
                onChange={(next) => update(index, next)}
              />
            )}
            <Button
              size="small"
              variant="quiet"
              onClick={() => remove(index)}
              aria-label={t("gateway.plugins.removeItem")}
            >
              ×
            </Button>
          </div>
        ))}
        <Button size="small" variant="secondary" className="f-plugin-row-add" onClick={append}>
          {t("gateway.plugins.addItem")}
        </Button>
      </div>
    </FieldFrame>
  );
}

function ArrayItemInput({
  id,
  label,
  schema,
  kind,
  value,
  onChange,
}: {
  id: string;
  label: string;
  schema: JsonSchemaProperty;
  kind: ReturnType<typeof itemKind>;
  value: unknown;
  onChange: (value: unknown) => void;
}) {
  if (kind === "boolean") {
    return (
      <label className="f-check-option">
        <Checkbox
          checked={value === true}
          onChange={(event) => onChange(event.target.checked)}
        />
        <span>{label}</span>
      </label>
    );
  }

  if (kind === "enum") {
    const options = enumValues(schema) ?? [];

    return (
      <Select
        id={id}
        aria-label={label}
        value={typeof value === "string" ? value : ""}
        onChange={(event) => onChange(event.target.value)}
      >
        <option value="">—</option>
        {options.map((option) => (
          <option key={String(option)} value={String(option)}>
            {String(option)}
          </option>
        ))}
      </Select>
    );
  }

  const numeric = kind === "number" || kind === "integer";

  return (
    <Input
      id={id}
      aria-label={label}
      type={numeric ? "number" : "text"}
      step={kind === "integer" ? 1 : "any"}
      value={typeof value === "number" || typeof value === "string" ? String(value) : ""}
      onChange={(event) =>
        onChange(numeric
          ? event.target.value === "" ? "" : Number(event.target.value)
          : event.target.value)}
    />
  );
}
