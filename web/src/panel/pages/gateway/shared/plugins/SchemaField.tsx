import { useI18n } from "@/shared/i18n/I18nProvider";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { PluginHint } from "./PluginHint";
import { SchemaArrayField, safeId, type ObjectFieldsRenderer } from "./SchemaArrayField";
import { SchemaMapField } from "./SchemaMapField";
import { SchemaScalarField } from "./SchemaScalarField";
import { usePluginFieldError } from "./pluginWorkbenchContext";
import {
  requiredNames,
  schemaKind,
  schemaProperties,
  type JsonSchemaProperty,
  type PluginJsonSchema,
} from "./pluginSchema";
import { usePluginCopy } from "./usePluginCopy";
import "./PluginWorkbench.css";

export function joinPath(base: string, name: string): string {
  return base.length === 0 ? name : `${base}.${name}`;
}

export function SchemaPropertyList({
  plugin,
  root,
  schema,
  basePath,
  value,
  onChange,
  onJsonError,
  secrets,
}: {
  plugin: string;
  root: PluginJsonSchema;
  schema: JsonSchemaProperty;
  basePath: string;
  value: Record<string, unknown>;
  onChange: (value: Record<string, unknown>) => void;
  onJsonError?: (path: string, message: string | null) => void;
  secrets: Set<string>;
}) {
  const properties = schemaProperties(schema as PluginJsonSchema);
  const required = requiredNames(schema);

  return (
    <>
      {properties.map((property) => {
        const path = joinPath(basePath, property.name);

        return (
          <SchemaField
            key={path}
            plugin={plugin}
            root={root}
            path={path}
            name={property.name}
            property={property}
            required={required.has(property.name)}
            secret={secrets.has(path)}
            value={value[property.name]}
            onChange={(next) => onChange({ ...value, [property.name]: next })}
            onJsonError={onJsonError
              ? (message) => onJsonError(path, message)
              : undefined}
            secrets={secrets}
          />
        );
      })}
    </>
  );
}

/** 供数组元素复用对象字段渲染，避免循环依赖。 */
export const renderObjectFields: ObjectFieldsRenderer = ({
  plugin,
  root,
  schema,
  path,
  value,
  onChange,
  onJsonError,
  secrets,
}) => (
  <SchemaPropertyList
    plugin={plugin}
    root={root}
    schema={schema}
    basePath={path}
    value={value}
    onChange={onChange}
    onJsonError={onJsonError ? (_path, message) => onJsonError(message) : undefined}
    secrets={secrets}
  />
);

export function SchemaField({
  plugin,
  root,
  path,
  name,
  property,
  required,
  secret,
  value,
  onChange,
  onJsonError,
  secrets,
}: {
  plugin: string;
  root: PluginJsonSchema;
  path: string;
  name: string;
  property: JsonSchemaProperty;
  required: boolean;
  secret: boolean;
  value: unknown;
  onChange: (value: unknown) => void;
  onJsonError?: (message: string | null) => void;
  secrets: Set<string>;
}) {
  const { t } = useI18n();
  const copy = usePluginCopy();
  const kind = schemaKind(property);
  const id = safeId(path);
  const serverError = usePluginFieldError(`${plugin}.${path}`);

  if (kind === "object") {
    const objectValue = value && typeof value === "object" && !Array.isArray(value)
      ? (value as Record<string, unknown>)
      : {};
    const resolved = copy.fieldLabel(plugin, name);
    const hint = copy.fieldHint(plugin, name, { schema: property.description });

    return (
      <fieldset className="f-plugin-subgroup">
        <legend>
          {resolved.label}
          {resolved.code ? <code className="f-field__code">{resolved.code}</code> : null}
          {required ? <StatusBadge>{t("common.required")}</StatusBadge> : null}
        </legend>
        {hint ? (
          <p className="f-plugin-hint">
            <PluginHint hint={hint} />
          </p>
        ) : null}
        {serverError ? <p className="f-field__error">{serverError}</p> : null}
        <div className="f-plugin-form-grid">
          {renderObjectFields({
            plugin,
            root,
            schema: property,
            path,
            value: objectValue,
            onChange,
            onJsonError,
            secrets,
          })}
        </div>
      </fieldset>
    );
  }

  if (kind === "array") {
    return (
      <SchemaArrayField
        plugin={plugin}
        root={root}
        path={path}
        name={name}
        property={property}
        required={required}
        value={value}
        onChange={onChange}
        onJsonError={onJsonError}
        secrets={secrets}
        renderObjectFields={renderObjectFields}
      />
    );
  }

  if (kind === "map") {
    return (
      <SchemaMapField
        plugin={plugin}
        root={root}
        path={path}
        name={name}
        property={property}
        required={required}
        value={value}
        onChange={onChange}
      />
    );
  }

  return (
    <SchemaScalarField
      id={id}
      path={path}
      plugin={plugin}
      name={name}
      property={property}
      required={required}
      secret={secret}
      value={value}
      onChange={onChange}
      onJsonError={onJsonError}
    />
  );
}
