import { useI18n } from "@/shared/i18n/I18nProvider";
import { Checkbox, FieldFrame, Input, Select } from "@/shared/components/ui/FormControls";
import { JsonTextInput } from "./JsonTextInput";
import { PluginHint } from "./PluginHint";
import { SecretTextInput } from "./SecretTextInput";
import { enumValues, schemaKind, type JsonSchemaProperty } from "./pluginSchema";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginFieldError } from "./pluginWorkbenchContext";
import "./PluginWorkbench.css";

function optionValue(value: unknown): string {
  return typeof value === "string" ? value : JSON.stringify(value);
}

function describedBy(id: string, hint: boolean, error: boolean): string | undefined {
  const ids = [hint ? `${id}-hint` : null, error ? `${id}-error` : null].filter(Boolean);
  return ids.length > 0 ? ids.join(" ") : undefined;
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
    ? "f-plugin-field--half"
    : "f-plugin-field--full";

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
        <label className="f-check-option">
          <Checkbox
            checked={value === true}
            onChange={(event) => onChange(event.target.checked)}
          />
          <span>
            {label}
            {labelCode ? <code className="f-field__code">{labelCode}</code> : null}
          </span>
        </label>
        {serverError ? <p className="f-field__error">{serverError}</p> : null}
      </div>
    );
  }

  if (kind === "enum") {
    const options = (enumValues(property) ?? []).filter((item) => item !== undefined);

    return (
      <FieldFrame
        label={label}
        labelCode={labelCode}
        htmlFor={id}
        hint={hintNode}
        error={serverError}
        className={span}
      >
        <Select
          id={id}
          value={value === undefined || value === null ? "" : optionValue(value)}
          aria-describedby={describedBy(id, Boolean(hintNode), Boolean(serverError))}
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
        </Select>
      </FieldFrame>
    );
  }

  if (kind === "number" || kind === "integer") {
    return (
      <FieldFrame
        label={label}
        labelCode={labelCode}
        htmlFor={id}
        hint={hintNode}
        error={serverError}
        className={span}
      >
        <Input
          id={id}
          type="number"
          step={kind === "integer" ? 1 : "any"}
          min={property.minimum}
          max={property.maximum}
          value={typeof value === "number" || typeof value === "string" ? String(value) : ""}
          aria-describedby={describedBy(id, Boolean(hintNode), Boolean(serverError))}
          onChange={(event) =>
            onChange(event.target.value === "" ? undefined : Number(event.target.value))
          }
        />
      </FieldFrame>
    );
  }

  return (
    <FieldFrame
      label={label}
      labelCode={labelCode}
      htmlFor={id}
      hint={hintNode}
      error={serverError}
      className={span}
    >
      <Input
        id={id}
        value={typeof value === "string" || typeof value === "number" ? String(value) : ""}
        aria-describedby={describedBy(id, Boolean(hintNode), Boolean(serverError))}
        onChange={(event) => onChange(event.target.value)}
      />
    </FieldFrame>
  );
}
