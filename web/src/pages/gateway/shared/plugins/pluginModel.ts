import type { PluginDefinition, PluginField } from "@/api/types";

export type PluginValues = Record<string, Record<string, unknown>>;

export type JsonSchemaProperty = {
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
  patternProperties?: Record<string, JsonSchemaProperty>;
  additionalProperties?: boolean | JsonSchemaProperty;
};

export type PluginJsonSchema = JsonSchemaProperty & {
  title?: string;
  encrypt_fields?: string[];
};

export type NamedProperty = JsonSchemaProperty & { name: string };

/** Schema JSON arrives as text from the plugin catalog; an unparsable schema is ignored. */
export function parseSchema(text: string): PluginJsonSchema | null {
  try {
    const value = JSON.parse(text);
    return value && typeof value === "object" ? (value as PluginJsonSchema) : null;
  } catch {
    return null;
  }
}

export function schemaProperties(schema: PluginJsonSchema | null): NamedProperty[] {
  if (!schema?.properties) {
    return [];
  }

  return Object.entries(schema.properties)
    .filter(([name]) => !name.startsWith("_"))
    .map(([name, property]) => ({ ...property, name }));
}

export function isRequired(schema: PluginJsonSchema | null, name: string): boolean {
  return Boolean(schema?.required?.includes(name));
}

export type PropertyKind = "boolean" | "enum" | "number" | "integer" | "string" | "json";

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

function enumValues(property: JsonSchemaProperty): unknown[] | null {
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

export function propertyKind(property: JsonSchemaProperty): PropertyKind {
  if (enumValues(property)) {
    return "enum";
  }

  if (property.oneOf || property.anyOf) {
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

  if (type === "object" || type === "array") {
    return "json";
  }

  if (
    property.properties
    || property.items
    || property.patternProperties
    || property.additionalProperties
  ) {
    return "json";
  }

  return "string";
}

export function schemaDefaults(schema: PluginJsonSchema | null): Record<string, unknown> {
  const value: Record<string, unknown> = {};

  for (const property of schemaProperties(schema)) {
    if (property.default !== undefined && property.default !== null) {
      value[property.name] = property.default;
    }
  }

  return value;
}

export function typedDefaults(fields: PluginField[]): Record<string, unknown> {
  const value: Record<string, unknown> = {};

  for (const field of fields) {
    if (field.default === null || field.default === undefined) {
      continue;
    }

    value[field.name] = field.type === "headers" ? {} : field.default;
  }

  return value;
}

/** Drops untouched placeholders so the backend receives only configured fields. */
export function cleanPlugin(plugin: Record<string, unknown>): Record<string, unknown> {
  const result: Record<string, unknown> = {};

  for (const [key, value] of Object.entries(plugin)) {
    if (value === "" || value === null || value === undefined) {
      continue;
    }

    if (Array.isArray(value) && value.length === 0) {
      continue;
    }

    if (key.endsWith(".headers") || key === "headers.set" || key === "headers.add") {
      const headers = Object.fromEntries(
        Object.entries(value as Record<string, string>).filter(([name]) => name.trim()),
      );

      if (Object.keys(headers).length === 0) {
        continue;
      }

      result[key] = headers;
      continue;
    }

    result[key] = value;
  }

  return result;
}

export function cleanPlugins(value: PluginValues): Record<string, unknown> {
  return Object.fromEntries(
    Object.entries(value).map(([name, plugin]) => [name, cleanPlugin(plugin)]),
  );
}

export function filterByPosition<T extends { name: string; positions: string[] }>(
  items: T[],
  position: string,
  blocked: string[] = [],
): T[] {
  return items.filter(
    (item) => item.positions.includes(position) && !blocked.includes(item.name),
  );
}

/** Typed plugins that cannot work on the current route are hidden rather than offered. */
export function filterTypedForRoute(
  definitions: PluginDefinition[],
  position: string,
  options: { apiKey: boolean; upstreamScheme: string },
): PluginDefinition[] {
  return definitions.filter((plugin) => {
    if (!plugin.positions.includes(position)) {
      return false;
    }

    if (plugin.requiresApiKeyAuth && !options.apiKey) {
      return false;
    }

    const scheme = plugin.requiredUpstreamScheme;
    if (scheme) {
      if (scheme === "ws") {
        if (options.upstreamScheme !== "ws" && options.upstreamScheme !== "wss") {
          return false;
        }
      } else if (scheme !== options.upstreamScheme) {
        return false;
      }
    }

    return true;
  });
}
