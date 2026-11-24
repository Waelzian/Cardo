import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { JsonTextInput } from "./JsonTextInput";
import { SecretTextInput } from "./SecretTextInput";
import { enumValues, schemaKind, type JsonSchemaProperty } from "./pluginSchema";

function optionValue(value: unknown): string {
  return typeof value === "string" ? value : JSON.stringify(value);
}

export function SchemaScalarField({
  id,
  name,
  property,
  required,
  secret,
  value,
  onChange,
  onJsonError,
}: {
  id: string;
  name: string;
  property: JsonSchemaProperty;
  required: boolean;
  secret: boolean;
  value: unknown;
  onChange: (value: unknown) => void;
  onJsonError?: (message: string | null) => void;
}) {
  const { t } = useI18n();
  const kind = schemaKind(property);
  const hint = property.description
    ?? (required ? t("gateway.plugins.requiredHint") : undefined);

  if (secret && kind === "string") {
    return (
      <SecretTextInput
        id={id}
        label={name}
        hint={property.description}
        value={value}
        onChange={onChange}
      />
    );
  }

  if (kind === "json") {
    return (
      <JsonTextInput
        id={id}
        label={name}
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
          {name}
          {required ? <span className="tag tag--dim">{t("common.required")}</span> : null}
        </span>
      </label>
    );
  }

  if (kind === "enum") {
    const options = (enumValues(property) ?? []).filter((item) => item !== undefined);

    return (
      <Field label={name} htmlFor={id} hint={hint}>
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
      <Field label={name} htmlFor={id} hint={hint}>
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
    <Field label={name} htmlFor={id} hint={hint}>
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
