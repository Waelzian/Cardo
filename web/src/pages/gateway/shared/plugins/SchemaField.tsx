import { useI18n } from "@/i18n/I18nProvider";
import { SchemaArrayField, safeId, type ObjectFieldsRenderer } from "./SchemaArrayField";
import { SchemaMapField } from "./SchemaMapField";
import { SchemaScalarField } from "./SchemaScalarField";
import {
  requiredNames,
  schemaKind,
  schemaProperties,
  type JsonSchemaProperty,
  type PluginJsonSchema,
} from "./pluginSchema";

export function joinPath(base: string, name: string): string {
  return base.length === 0 ? name : `${base}.${name}`;
}

export function SchemaPropertyList({
  root,
  schema,
  basePath,
  value,
  onChange,
  onJsonError,
  secrets,
}: {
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
  root,
  schema,
  path,
  value,
  onChange,
  onJsonError,
  secrets,
}) => (
  <SchemaPropertyList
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
  const kind = schemaKind(property);
  const id = safeId(path);

  if (kind === "object") {
    const objectValue = value && typeof value === "object" && !Array.isArray(value)
      ? (value as Record<string, unknown>)
      : {};

    return (
      <fieldset className="plugin-subgroup">
        <legend>
          {name}
          {required ? <span className="tag tag--dim">{t("common.required")}</span> : null}
        </legend>
        {property.description ? <p className="hint">{property.description}</p> : null}
        <div className="plugin-fields plugin-fields--nested">
          {renderObjectFields({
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
