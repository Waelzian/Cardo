import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FieldFrame, Input, Select } from "@/shared/components/ui/FormControls";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { JsonTextInput } from "./JsonTextInput";
import { PluginHint } from "./PluginHint";
import { safeId } from "./SchemaArrayField";
import {
  enumValues,
  mapValueSchema,
  schemaKind,
  type JsonSchemaProperty,
  type PluginJsonSchema,
} from "./pluginSchema";
import { usePluginCopy } from "./usePluginCopy";
import "./PluginWorkbench.css";

export function SchemaMapField({
  plugin,
  root,
  path,
  name,
  property,
  required,
  value,
  onChange,
}: {
  plugin: string;
  root: PluginJsonSchema;
  path: string;
  name: string;
  property: JsonSchemaProperty;
  required: boolean;
  value: unknown;
  onChange: (value: unknown) => void;
}) {
  const { t } = useI18n();
  const copy = usePluginCopy();
  const entries = value && typeof value === "object" && !Array.isArray(value)
    ? Object.entries(value as Record<string, unknown>)
    : [];
  const valueSchema = mapValueSchema(root, property);
  const kind = valueSchema ? schemaKind(valueSchema) : "string";
  const resolved = copy.fieldLabel(plugin, name);
  const hint = copy.fieldHint(plugin, name, { schema: property.description });
  const label = resolved.label;

  if (valueSchema && kind !== "string" && kind !== "number" && kind !== "integer"
    && kind !== "boolean" && kind !== "enum") {
    return (
      <div className="f-plugin-field--full">
        <JsonTextInput
          id={safeId(path)}
          label={label}
          labelCode={resolved.code ?? undefined}
          hint={hint ? <PluginHint hint={hint} /> : undefined}
          value={value}
          onChange={onChange}
        />
      </div>
    );
  }

  const update = (previousKey: string, nextKey: string, nextValue: unknown) => {
    const next: Record<string, unknown> = {};

    for (const [key, item] of entries) {
      if (key === previousKey) {
        next[nextKey] = nextValue;
      } else {
        next[key] = item;
      }
    }

    onChange(next);
  };

  return (
    <FieldFrame
      label={label}
      labelCode={resolved.code ?? undefined}
      hint={hint ? <PluginHint hint={hint} /> : undefined}
      className="f-plugin-field--full"
      trailing={required ? <StatusBadge>{t("common.required")}</StatusBadge> : null}
    >
      <div className="f-plugin-rows">
        {entries.map(([key, item]) => (
          <div className="f-plugin-row" key={`${path}-${key}`}>
            <Input
              aria-label={`${label} key`}
              value={key}
              onChange={(event) => update(key, event.target.value, item)}
            />
            {kind === "boolean" ? (
              <label className="f-check-option">
                <Checkbox
                  checked={item === true}
                  onChange={(event) => update(key, key, event.target.checked)}
                />
                <span>{key || "—"}</span>
              </label>
            ) : kind === "enum" && valueSchema ? (
              <Select
                aria-label={`${label} value`}
                value={typeof item === "string" ? item : ""}
                onChange={(event) => update(key, key, event.target.value)}
              >
                <option value="">—</option>
                {(enumValues(valueSchema) ?? []).map((option) => (
                  <option key={String(option)} value={String(option)}>
                    {String(option)}
                  </option>
                ))}
              </Select>
            ) : (
              <Input
                aria-label={`${label} value`}
                type={kind === "number" || kind === "integer" ? "number" : "text"}
                step={kind === "integer" ? 1 : "any"}
                value={typeof item === "number" || typeof item === "string" ? String(item) : ""}
                onChange={(event) =>
                  update(
                    key,
                    key,
                    kind === "number" || kind === "integer"
                      ? event.target.value === "" ? "" : Number(event.target.value)
                      : event.target.value,
                  )}
              />
            )}
            <Button
              size="small"
              variant="quiet"
              onClick={() => onChange(Object.fromEntries(entries.filter(([entryKey]) => entryKey !== key)))}
              aria-label={t("gateway.plugins.removeItem")}
            >
              ×
            </Button>
          </div>
        ))}
        <Button
          size="small"
          variant="secondary"
          className="f-plugin-row-add"
          onClick={() => onChange({ ...Object.fromEntries(entries), "": "" })}
        >
          {t("gateway.plugins.addItem")}
        </Button>
      </div>
    </FieldFrame>
  );
}
