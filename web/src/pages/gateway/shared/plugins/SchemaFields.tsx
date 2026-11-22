import type { PluginJsonSchema, NamedProperty } from "./pluginModel";
import { propertyKind, schemaProperties } from "./pluginModel";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { JsonTextInput } from "./TypedFieldInput";

function optionValue(value: unknown): string {
  return typeof value === "string" ? value : JSON.stringify(value);
}

export function SchemaFields({
  plugin,
  schema,
  value,
  onChange,
  onJsonError,
}: {
  plugin: string;
  schema: PluginJsonSchema | null;
  value: Record<string, unknown>;
  onChange: (value: Record<string, unknown>) => void;
  onJsonError?: (fieldName: string, message: string | null) => void;
}) {
  const { t } = useI18n();
  const properties = schemaProperties(schema);

  if (properties.length === 0) {
    return (
      <JsonTextInput
        id={`schema-${plugin}-raw`}
        label={t("gateway.plugins.rawConfig")}
        hint={t("gateway.plugins.rawConfigHint")}
        value={value}
        rows={6}
        onChange={(next) => {
          if (next && typeof next === "object" && !Array.isArray(next)) {
            onChange(next as Record<string, unknown>);
          } else {
            onChange({});
          }
        }}
        onError={(message) => onJsonError?.("__raw", message)}
      />
    );
  }

  return (
    <>
      {properties.map((property) => (
        <SchemaField
          key={property.name}
          plugin={plugin}
          property={property}
          required={Boolean(schema?.required?.includes(property.name))}
          value={value[property.name]}
          onChange={(next) => onChange({ ...value, [property.name]: next })}
          onJsonError={onJsonError
            ? (message) => onJsonError(property.name, message)
            : undefined}
        />
      ))}
    </>
  );
}

function SchemaField({
  plugin,
  property,
  required,
  value,
  onChange,
  onJsonError,
}: {
  plugin: string;
  property: NamedProperty;
  required: boolean;
  value: unknown;
  onChange: (value: unknown) => void;
  onJsonError?: (message: string | null) => void;
}) {
  const { t } = useI18n();
  const id = `schema-${plugin}-${property.name}`.replaceAll(/[^a-zA-Z0-9_-]/g, "-");
  const kind = propertyKind(property);
  const hint = property.description
    ?? (required ? t("gateway.plugins.requiredHint") : undefined);

  if (kind === "json") {
    return (
      <JsonTextInput
        id={id}
        label={property.name}
        hint={hint}
        value={value}
        onChange={onChange}
        onError={onJsonError}
      />
    );
  }

  if (kind === "boolean") {
    return (
      <label className="check">
        <input
          type="checkbox"
          checked={value === true}
          onChange={(event) => onChange(event.target.checked)}
        />
        <span>
          {property.name}
          {required ? <span className="tag tag--dim">{t("common.required")}</span> : null}
        </span>
      </label>
    );
  }

  if (kind === "enum") {
    const options = (property.enum
      ?? property.oneOf?.map((item) => item.const ?? item.enum?.[0])
      ?? property.anyOf?.map((item) => item.const ?? item.enum?.[0])
      ?? []).filter((item) => item !== undefined);

    return (
      <Field label={property.name} htmlFor={id} hint={hint}>
        <div className="field">
          <select
            id={id}
            value={value === undefined || value === null ? "" : optionValue(value)}
            onChange={(event) => {
              if (event.target.value === "") {
                onChange(undefined);
                return;
              }

              const match = options.find((item) => optionValue(item) === event.target.value);
              onChange(match);
            }}
          >
            <option value="">—</option>
            {options.map((item) => (
              <option key={optionValue(item)} value={optionValue(item)}>
                {optionValue(item)}
              </option>
            ))}
          </select>
        </div>
      </Field>
    );
  }

  if (kind === "number" || kind === "integer") {
    return (
      <Field label={property.name} htmlFor={id} hint={hint}>
        <div className="field">
          <input
            id={id}
            type="number"
            step={kind === "integer" ? 1 : "any"}
            min={property.minimum}
            max={property.maximum}
            value={typeof value === "number" || typeof value === "string" ? String(value) : ""}
            onChange={(event) =>
              onChange(event.target.value === "" ? undefined : Number(event.target.value))
            }
          />
        </div>
      </Field>
    );
  }

  return (
    <Field label={property.name} htmlFor={id} hint={hint}>
      <div className="field">
        <input
          id={id}
          value={typeof value === "string" || typeof value === "number" ? String(value) : ""}
          onChange={(event) => onChange(event.target.value)}
        />
      </div>
    </Field>
  );
}
