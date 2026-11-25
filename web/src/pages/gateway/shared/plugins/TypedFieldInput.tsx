import type { PluginField } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { JsonTextInput } from "./JsonTextInput";
import { PluginHeadersInput } from "./PluginHeadersInput";
import { PluginHint } from "./PluginHint";
import { SchemaField } from "./SchemaField";
import { SecretTextInput } from "./SecretTextInput";
import { resolveSchemaPath, schemaKind, type PluginJsonSchema } from "./pluginSchema";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginFieldError } from "./pluginWorkbenchContext";

const HALF_FIELDS = new Set([
  "boolean",
  "enum",
  "number",
  "integer",
  "text",
  "number_or_variable",
  "string_list",
  "string_list_or_wildcard",
  "int_list",
]);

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
  const copy = usePluginCopy();
  const id = `plugin-${plugin}-${field.name}`.replaceAll(".", "-");
  const resolved = copy.fieldLabel(plugin, field.name);
  const label = resolved.label;
  const labelCode = resolved.code ?? undefined;
  const span = HALF_FIELDS.has(field.type) ? "plugin-field--half" : "plugin-field--full";
  const schemaProperty = schema ? resolveSchemaPath(schema, field.name) : null;
  const hint = copy.fieldHint(plugin, field.name, {
    backend: field.description,
    schema: schemaProperty?.description,
  });
  const hintNode = hint ? <PluginHint hint={hint} /> : undefined;
  const serverError = usePluginFieldError(`${plugin}.${field.name}`);

  if (field.type === "json") {
    const kind = schemaProperty ? schemaKind(schemaProperty) : "json";

    if (schema && schemaProperty && kind !== "json") {
      return (
        <SchemaField
          plugin={plugin}
          root={schema}
          path={field.name}
          name={field.name}
          property={schemaProperty}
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
      <div className={span}>
        <JsonTextInput
          id={id}
          label={label}
          labelCode={labelCode}
          hint={hintNode}
          value={value}
          errors={serverError ? [{ field: field.name, message: serverError }] : undefined}
          onChange={onChange}
          onError={onJsonError}
        />
      </div>
    );
  }

  if (secretFields.includes(field.name)) {
    return (
      <div className={span}>
        <SecretTextInput
          id={id}
          label={label}
          labelCode={labelCode}
          hint={hintNode}
          value={value}
          onChange={onChange}
          clearKey={`${plugin}.${field.name}`}
          canClear={!field.required}
          error={serverError}
        />
      </div>
    );
  }

  if (field.type === "boolean") {
    return (
      <div className={span}>
        <label className="check">
          <input
            type="checkbox"
            checked={value === true}
            onChange={(event) => onChange(event.target.checked)}
          />
          <span>
            {label}
            {labelCode ? <code className="plugin-field-code">{labelCode}</code> : null}
          </span>
        </label>
        {serverError ? <span className="field-error">{serverError}</span> : null}
      </div>
    );
  }

  if (field.type === "enum") {
    return (
      <Field label={label} labelCode={labelCode} htmlFor={id} hint={hintNode} error={serverError} className={span}>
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
    return (
      <PluginHeadersInput
        id={id}
        label={label}
        labelCode={labelCode}
        hint={hintNode}
        value={value}
        onChange={onChange}
        error={serverError}
      />
    );
  }

  if (field.type === "number_or_variable") {
    const text = typeof value === "number" || typeof value === "string" ? String(value) : "";
    return (
      <Field label={label} labelCode={labelCode} htmlFor={id} hint={hintNode} error={serverError} className={span}>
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
      <Field
        label={label}
        labelCode={labelCode}
        htmlFor={id}
        hint={hintNode ?? t("gateway.plugins.wildcardHint")}
        error={serverError}
        className={span}
      >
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

  if (field.type === "string_list" || field.type === "int_list") {
    const text = Array.isArray(value) ? value.join(", ") : "";

    return (
      <Field label={label} labelCode={labelCode} htmlFor={id} hint={hintNode} error={serverError} className={span}>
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
    <Field label={label} labelCode={labelCode} htmlFor={id} hint={hintNode} error={serverError} className={span}>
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
