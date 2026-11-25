import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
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
      <div className="plugin-field--full">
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
    <Field
      label={label}
      labelCode={resolved.code ?? undefined}
      htmlFor={safeId(path)}
      hint={hint ? <PluginHint hint={hint} /> : undefined}
      className="plugin-field--full"
      trailing={required ? <span className="tag tag--dim">{t("common.required")}</span> : null}
    >
      <div className="plugin-rows">
        {entries.map(([key, item]) => (
          <div className="plugin-row" key={`${path}-${key}`}>
            <div className="field">
              <input
                aria-label={`${label} key`}
                value={key}
                onChange={(event) => update(key, event.target.value, item)}
              />
            </div>
            {kind === "boolean" ? (
              <label className="check">
                <input
                  type="checkbox"
                  checked={item === true}
                  onChange={(event) => update(key, key, event.target.checked)}
                />
                <span>{key}</span>
              </label>
            ) : kind === "enum" && valueSchema ? (
              <div className="field">
                <select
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
                </select>
              </div>
            ) : (
              <div className="field">
                <input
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
              </div>
            )}
            <button
              type="button"
              className="btn btn-small btn-quiet"
              onClick={() => onChange(Object.fromEntries(entries.filter(([entryKey]) => entryKey !== key)))}
              aria-label={t("gateway.plugins.removeItem")}
            >
              ×
            </button>
          </div>
        ))}
        <button
          type="button"
          className="btn btn-small"
          onClick={() => onChange({ ...Object.fromEntries(entries), "": "" })}
        >
          {t("gateway.plugins.addItem")}
        </button>
      </div>
    </Field>
  );
}
