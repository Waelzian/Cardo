import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { JsonTextInput } from "./JsonTextInput";
import { PluginHint } from "./PluginHint";
import { SecretTextInput } from "./SecretTextInput";
import { enumValues, schemaKind, type JsonSchemaProperty } from "./pluginSchema";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginFieldError } from "./pluginWorkbenchContext";

function optionValue(value: unknown): string {
  return typeof value === "string" ? value : JSON.stringify(value);
}

export function SchemaScalarField({
  id,
  path,
  plugin,
  name,
  property,
  required,
  secret,
  value,
  onChange,
  onJsonError,
}: {
  id: string;
  path: string;
  plugin: string;
  name: string;
  property: JsonSchemaProperty;
  required: boolean;
  secret: boolean;
  value: unknown;
  onChange: (value: unknown) => void;
  onJsonError?: (message: string | null) => void;
}) {
  const { t } = useI18n();
  const copy = usePluginCopy();
  const kind = schemaKind(property);
  const resolved = copy.fieldLabel(plugin, name);
  const label = resolved.label;
  const labelCode = resolved.code ?? undefined;
  const hint = copy.fieldHint(plugin, name, { schema: property.description })
    ?? (required ? { text: t("gateway.plugins.requiredHint"), upstream: false } : null);
  const hintNode = hint ? <PluginHint hint={hint} /> : undefined;
  const serverError = usePluginFieldError(`${plugin}.${path}`);
  const span = kind === "boolean" || kind === "enum" || kind === "number"
    || kind === "integer" || kind === "string"
    ? "plugin-field--half"
    : "plugin-field--full";

  if (secret && kind === "string") {
    return (
      <div className={span}>
        <SecretTextInput
          id={id}
          label={label}
          labelCode={labelCode}
          hint={hintNode}
          value={value}
          onChange={onChange}
          clearKey={`${plugin}.${path}`}
          canClear={!required}
          error={serverError}
        />
      </div>
    );
  }

  if (kind === "json") {
    return (
      <div className={span}>
        <JsonTextInput
          id={id}
          label={label}
          labelCode={labelCode}
          hint={hintNode}
          value={value}
          errors={serverError ? [{ field: path, message: serverError }] : undefined}
          onChange={onChange}
          onError={onJsonError}
        />
      </div>
    );
  }

  if (kind === "boolean") {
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
            {required ? <span className="tag tag--dim">{t("common.required")}</span> : null}
          </span>
        </label>
        {serverError ? <span className="field-error">{serverError}</span> : null}
      </div>
    );
  }

  if (kind === "enum") {
    const options = (enumValues(property) ?? []).filter((item) => item !== undefined);

    return (
      <Field label={label} labelCode={labelCode} htmlFor={id} hint={hintNode} error={serverError} className={span}>
        <div className="field">
          <select
            id={id}
            value={value === undefined || value === null ? "" : optionValue(value)}
            onChange={(event) => {
              if (event.target.value === "") {
                onChange(undefined);
                return;
              }

              onChange(options.find((item) => optionValue(item) === event.target.value));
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
      <Field label={label} labelCode={labelCode} htmlFor={id} hint={hintNode} error={serverError} className={span}>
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
    <Field label={label} labelCode={labelCode} htmlFor={id} hint={hintNode} error={serverError} className={span}>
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
