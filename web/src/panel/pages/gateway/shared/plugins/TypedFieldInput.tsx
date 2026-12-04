import type { PluginField } from "@/shared/api/types";
import { Checkbox, FieldFrame, Select } from "@/shared/components/ui/FormControls";
import { JsonTextInput } from "./JsonTextInput";
import { PluginHeadersInput } from "./PluginHeadersInput";
import { PluginHint } from "./PluginHint";
import { SchemaField } from "./SchemaField";
import { SecretTextInput } from "./SecretTextInput";
import { TypedTextControl } from "./TypedTextFields";
import { resolveSchemaPath, schemaKind, type PluginJsonSchema } from "./pluginSchema";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginFieldError } from "./pluginWorkbenchContext";
import "./PluginWorkbench.css";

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

function describedBy(id: string, hint: boolean, error: boolean): string | undefined {
  const ids = [hint ? `${id}-hint` : null, error ? `${id}-error` : null].filter(Boolean);
  return ids.length > 0 ? ids.join(" ") : undefined;
}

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
  const copy = usePluginCopy();
  const id = `plugin-${plugin}-${field.name}`.replaceAll(".", "-");
  const resolved = copy.fieldLabel(plugin, field.name);
  const label = resolved.label;
  const labelCode = resolved.code ?? undefined;
  const span = HALF_FIELDS.has(field.type) ? "f-plugin-field--half" : "f-plugin-field--full";
  const schemaProperty = schema ? resolveSchemaPath(schema, field.name) : null;
  const hint = copy.fieldHint(plugin, field.name, {
    backend: field.description,
    schema: schemaProperty?.description,
  });
  const hintNode = hint ? <PluginHint hint={hint} /> : undefined;
  const serverError = usePluginFieldError(`${plugin}.${field.name}`);
  const described = describedBy(id, Boolean(hintNode), Boolean(serverError));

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

  if (field.type === "enum") {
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
          value={typeof value === "string" ? value : ""}
          aria-describedby={described}
          aria-invalid={serverError ? true : undefined}
          onChange={(event) => onChange(event.target.value)}
        >
          <option value="">—</option>
          {(field.enumValues ?? []).map((option) => (
            <option key={option} value={option}>
              {option}
            </option>
          ))}
        </Select>
      </FieldFrame>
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

  return (
    <TypedTextControl
      id={id}
      label={label}
      labelCode={labelCode}
      field={field}
      value={value}
      onChange={onChange}
      hint={hintNode}
      error={serverError}
      span={span}
    />
  );
}
