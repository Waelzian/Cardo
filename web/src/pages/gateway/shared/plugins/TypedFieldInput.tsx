import type { PluginField } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { JsonTextInput } from "./JsonTextInput";
import { SchemaField } from "./SchemaField";
import { SecretTextInput } from "./SecretTextInput";
import { resolveSchemaPath, schemaKind, type PluginJsonSchema } from "./pluginSchema";

type Headers = Record<string, string>;

export function TypedFieldInput({
  plugin,
  field,
  value,
  onChange,
  onJsonError,
  schema,
  secretFields = [],
}: {
  plugin: string;
  field: PluginField;
  value: unknown;
  onChange: (value: unknown) => void;
  onJsonError?: (message: string | null) => void;
  schema?: PluginJsonSchema | null;
  secretFields?: string[];
}) {
  const { t } = useI18n();
  const id = `plugin-${plugin}-${field.name}`.replaceAll(".", "-");
  const label = field.name;
  const hint = field.description ?? undefined;

  if (field.type === "json") {
    const property = schema ? resolveSchemaPath(schema, field.name) : null;
    const kind = property ? schemaKind(property) : "json";

    if (schema && property && kind !== "json") {
      return (
        <SchemaField
          root={schema}
          path={field.name}
          name={field.name}
          property={property}
          required={field.required}
          secret={secretFields.includes(field.name)}
          value={value}
          onChange={onChange}
          onJsonError={onJsonError}
          secrets={new Set(secretFields)}
        />
      );
    }

    return (
      <JsonTextInput
        id={id}
        label={label}
        hint={hint}
        value={value}
        onChange={onChange}
        onError={onJsonError}
      />
    );
  }

  if (secretFields.includes(field.name)) {
    return (
      <SecretTextInput
        id={id}
        label={label}
        hint={field.description ?? undefined}
        value={value}
        onChange={onChange}
      />
    );
  }

  if (field.type === "boolean") {
    return (
      <label className="check">
        <input
          type="checkbox"
          checked={value === true}
          onChange={(event) => onChange(event.target.checked)}
        />
        <span>{label}</span>
      </label>
    );
  }

  if (field.type === "enum") {
    return (
      <Field label={label} htmlFor={id} hint={hint}>
        <div className="field">
          <select
            id={id}
            value={typeof value === "string" ? value : ""}
            onChange={(event) => onChange(event.target.value)}
          >
            <option value="">—</option>
            {(field.enumValues ?? []).map((option) => (
              <option key={option} value={option}>
                {option}
              </option>
            ))}
          </select>
        </div>
      </Field>
    );
  }

  if (field.type === "headers") {
    const headers = (value && typeof value === "object" ? value : {}) as Headers;
    const entries = Object.entries(headers);

    return (
      <Field label={label} htmlFor={id} hint={hint}>
        <div className="plugin-headers">
          {entries.map(([header, headerValue], index) => (
            <div className="plugin-headers-row" key={`${header}-${index}`}>
              <div className="field">
                <input
                  aria-label={`${label} header`}
                  value={header}
                  onChange={(event) => {
                    const next = { ...headers };
                    delete next[header];
                    next[event.target.value] = headerValue;
                    onChange(next);
                  }}
                />
              </div>
              <div className="field">
                <input
                  aria-label={`${label} value`}
                  value={headerValue}
                  onChange={(event) => onChange({ ...headers, [header]: event.target.value })}
                />
              </div>
              <button
                type="button"
                className="btn btn-small btn-quiet"
                onClick={() => {
                  const next = { ...headers };
                  delete next[header];
                  onChange(next);
                }}
                aria-label={t("gateway.plugins.removeItem")}
              >
                ×
              </button>
            </div>
          ))}
          <button
            type="button"
            className="btn btn-small"
            onClick={() => onChange({ ...headers, "": "" })}
          >
            {t("gateway.plugins.addItem")}
          </button>
        </div>
      </Field>
    );
  }

  if (field.type === "number_or_variable") {
    const text = typeof value === "number" || typeof value === "string" ? String(value) : "";
    return (
      <Field label={label} htmlFor={id} hint={hint}>
        <div className="field">
          <input
            id={id}
            value={text}
            placeholder={t("gateway.plugins.numberOrVariable")}
            onChange={(event) => {
              const next = event.target.value;

              if (next.trim().length === 0) {
                onChange(undefined);
                return;
              }

              onChange(/^-?\d+(\.\d+)?$/.test(next.trim()) ? Number(next) : next);
            }}
          />
        </div>
      </Field>
    );
  }

  if (field.type === "string_list_or_wildcard") {
    const text = value === "*" ? "*" : Array.isArray(value) ? value.join(", ") : "";
    return (
      <Field label={label} htmlFor={id} hint={hint ?? t("gateway.plugins.wildcardHint")}>
        <div className="field">
          <input
            id={id}
            value={text}
            placeholder="*"
            onChange={(event) => {
              const next = event.target.value.trim();

              if (next.length === 0) {
                onChange(undefined);
                return;
              }

              if (next === "*") {
                onChange("*");
                return;
              }

              onChange(
                next
                  .split(",")
                  .map((item) => item.trim())
                  .filter(Boolean),
              );
            }}
          />
        </div>
      </Field>
    );
  }

  if (field.type === "string_list" || field.type === "int_list") {    const text = Array.isArray(value) ? value.join(", ") : "";
    return (
      <Field label={label} htmlFor={id} hint={hint}>
        <div className="field">
          <input
            id={id}
            value={text}
            placeholder="a, b, c"
            onChange={(event) =>
              onChange(
                event.target.value
                  .split(",")
                  .map((item) => item.trim())
                  .filter(Boolean)
                  .map((item) => (field.type === "int_list" ? Number(item) : item)),
              )}
          />
        </div>
      </Field>
    );
  }

  const numeric = field.type === "number" || field.type === "integer";
  const textValue = typeof value === "number" || typeof value === "string" ? String(value) : "";

  return (
    <Field label={label} htmlFor={id} hint={hint}>
      <div className="field">
        <input
          id={id}
          type={numeric ? "number" : "text"}
          step={field.type === "integer" ? 1 : "any"}
          min={field.min ?? undefined}
          max={field.max ?? undefined}
          value={textValue}
          onChange={(event) => {
            if (!numeric) {
              onChange(event.target.value);
              return;
            }

            onChange(event.target.value === "" ? undefined : Number(event.target.value));
          }}
        />
      </div>
    </Field>
  );
}
