export type JsonSchemaProperty = {
  $ref?: string;
  type?: string | string[];
  enum?: unknown[];
  const?: unknown;
  description?: string;
  default?: unknown;
  minimum?: number;
  maximum?: number;
  minLength?: number;
  maxLength?: number;
  properties?: Record<string, JsonSchemaProperty>;
  required?: string[];
  items?: JsonSchemaProperty;
  oneOf?: JsonSchemaProperty[];
  anyOf?: JsonSchemaProperty[];
  allOf?: JsonSchemaProperty[];
  patternProperties?: Record<string, JsonSchemaProperty>;
  additionalProperties?: boolean | JsonSchemaProperty;
};

export type PluginJsonSchema = JsonSchemaProperty & {
  title?: string;
  encrypt_fields?: string[];
  definitions?: Record<string, JsonSchemaProperty>;
  $defs?: Record<string, JsonSchemaProperty>;
};

export type NamedProperty = JsonSchemaProperty & { name: string };

export type SchemaKind =
  | "boolean"
  | "enum"
  | "number"
  | "integer"
  | "string"
  | "object"
  | "array"
  | "map"
  | "json";

/** Schema JSON arrives as text from the plugin catalog; an unparsable schema is ignored. */
export function parseSchema(text: string): PluginJsonSchema | null {
  try {
    const value = JSON.parse(text);
    return value && typeof value === "object" ? (value as PluginJsonSchema) : null;
  } catch {
    return null;
  }
}

function isObject(value: unknown): value is Record<string, unknown> {
  return Boolean(value) && typeof value === "object" && !Array.isArray(value);
}

function mergeSchema(base: JsonSchemaProperty, extra: JsonSchemaProperty): JsonSchemaProperty {
  return {
    ...base,
    ...extra,
    properties: extra.properties ?? base.properties,
    required: extra.required ?? base.required,
    items: extra.items ?? base.items,
  };
}

/** 解析本地 $ref 与 allOf；外部引用与循环引用按原样返回。 */
export function deref(
  root: JsonSchemaProperty,
  property: JsonSchemaProperty | undefined,
  depth = 0,
): JsonSchemaProperty {
  if (!property || depth > 6) {
    return property ?? {};
  }

  if (property.allOf?.length) {
    return property.allOf.reduce<JsonSchemaProperty>(
      (merged, item) => mergeSchema(merged, deref(root, item, depth + 1)),
      deref(root, { ...property, allOf: undefined }, depth + 1),
    );
  }

  const ref = property.$ref;
  if (!ref?.startsWith("#/")) {
    return property;
  }

  const segments = ref
    .slice(2)
    .split("/")
    .map((segment) => segment.replaceAll("~1", "/").replaceAll("~0", "~"));

  let target: unknown = root;

  for (const segment of segments) {
    if (!isObject(target)) {
      return property;
    }

    target = target[segment];
  }

  if (!isObject(target)) {
    return property;
  }

  return mergeSchema(
    deref(root, target as JsonSchemaProperty, depth + 1),
    { ...property, $ref: undefined },
  );
}

/** 解析点路径上的 schema，例如 headers.set 或 unhealthy.http_statuses。 */
export function resolveSchemaPath(
  root: PluginJsonSchema,
  path: string,
): JsonSchemaProperty | null {
  let current: JsonSchemaProperty = deref(root, root);

  for (const key of path.split(".")) {
    const properties = current.properties;

    if (!properties?.[key]) {
      return null;
    }

    current = deref(root, properties[key]);
  }

  return current;
}

export function schemaProperties(schema: PluginJsonSchema | null): NamedProperty[] {
  if (!schema?.properties) {
    return [];
  }

  return Object.entries(schema.properties)
    .filter(([name]) => !name.startsWith("_"))
    .map(([name, property]) => ({ ...deref(schema, property), name }));
}

export function requiredNames(schema: JsonSchemaProperty | null): Set<string> {
  return new Set(schema?.required ?? []);
}

function singleType(property: JsonSchemaProperty): string | undefined {
  if (typeof property.type === "string") {
    return property.type;
  }

  if (Array.isArray(property.type)) {
    const types = property.type.filter((item) => item !== "null");
    return types.length === 1 ? types[0] : undefined;
  }

  return undefined;
}

export function enumValues(property: JsonSchemaProperty): unknown[] | null {
  if (Array.isArray(property.enum) && property.enum.length > 0) {
    return property.enum;
  }

  const branch = property.oneOf ?? property.anyOf;
  if (!branch || branch.length === 0) {
    return null;
  }

  const values: unknown[] = [];

  for (const item of branch) {
    if (item.const !== undefined) {
      values.push(item.const);
    } else if (Array.isArray(item.enum) && item.enum.length === 1) {
      values.push(item.enum[0]);
    } else {
      return null;
    }
  }

  return values;
}

export function schemaKind(property: JsonSchemaProperty): SchemaKind {
  if (enumValues(property)) {
    return "enum";
  }

  if (property.oneOf?.length || property.anyOf?.length) {
    return "json";
  }

  const type = singleType(property);

  if (type === "boolean") {
    return "boolean";
  }

  if (type === "number") {
    return "number";
  }

  if (type === "integer") {
    return "integer";
  }

  if (type === "string") {
    return "string";
  }

  if (type === "array" || property.items) {
    return "array";
  }

  if (type === "object" || property.properties || property.patternProperties) {
    if (property.properties && Object.keys(property.properties).length > 0) {
      return "object";
    }

    if (property.patternProperties || property.additionalProperties) {
      return "map";
    }

    return "json";
  }

  return "string";
}

/** 数组元素的可渲染种类；无法结构化时返回 json。 */
export function itemKind(
  root: PluginJsonSchema,
  property: JsonSchemaProperty,
): SchemaKind {
  const items = deref(root, property.items);

  if (!property.items) {
    return "json";
  }

  return schemaKind(items);
}

/** 映射对象的值 schema；值为自由字符串时返回 null。 */
export function mapValueSchema(
  root: PluginJsonSchema,
  property: JsonSchemaProperty,
): JsonSchemaProperty | null {
  if (property.additionalProperties && property.additionalProperties !== true) {
    return deref(root, property.additionalProperties);
  }

  const pattern = Object.values(property.patternProperties ?? {})[0];
  return pattern ? deref(root, pattern) : null;
}

export function defaultValue(property: JsonSchemaProperty): unknown {
  return property.default ?? undefined;
}
