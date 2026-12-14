import type { PluginField } from "@/shared/api/types";
import { cleanPlugin, setPath, type PluginObject } from "./pluginPaths";
import { schemaProperties, type PluginJsonSchema } from "./pluginSchema";

export type { JsonSchemaProperty, NamedProperty, PluginJsonSchema } from "./pluginSchema";
export {
  parseSchema,
  schemaKind,
  schemaProperties,
  resolveSchemaPath,
  deref,
  enumValues,
  itemKind,
  mapValueSchema,
} from "./pluginSchema";

export type PluginValues = Record<string, PluginObject>;

export type AuthPlane = "cardo" | "native" | "none";

export type PluginContext = {
  position: string;
  apiKey: boolean;
  upstreamScheme: string | null;
  plane: AuthPlane;
};

export type AvailabilityReason =
  | { code: "requiresApiKey" }
  | { code: "requiresConsumer" }
  | { code: "identityCovered" }
  | { code: "generated" }
  | { code: "upstreamScheme"; scheme: string }
  | { code: "notOffered" };

export type PluginAvailability =
  | { ok: true }
  | { ok: false; reason: AvailabilityReason };

type DependencyCarrier = {
  requiresConsumer: boolean;
  requiresApiKeyAuth: boolean;
  requiredUpstreamScheme: string | null;
  authPlane?: string | null;
  generatedBy?: string | null;
  requiresCredentialType?: string | null;
};

export type PluginDependency = DependencyCarrier & { name: string };

const CONSUMER_KEY_PLUGINS = new Set(["limit-req", "limit-conn", "limit-count"]);

export function supportsConsumerKey(name: string): boolean {
  return CONSUMER_KEY_PLUGINS.has(name);
}

export function availabilityOf(
  plugin: DependencyCarrier,
  context: Pick<PluginContext, "apiKey" | "upstreamScheme" | "plane">,
): PluginAvailability {
  if (plugin.authPlane === "native" && context.plane !== "native") {
    return { ok: false, reason: { code: "identityCovered" } };
  }

  if (plugin.generatedBy
    && (plugin.generatedBy === "traffic-split" || context.plane !== "native")) {
    return { ok: false, reason: { code: "generated" } };
  }

  if (plugin.requiresApiKeyAuth && !context.apiKey && context.plane !== "native") {
    return { ok: false, reason: { code: "requiresApiKey" } };
  }

  if (plugin.requiresConsumer && !context.apiKey && context.plane !== "native") {
    return { ok: false, reason: { code: "requiresConsumer" } };
  }

  const scheme = plugin.requiredUpstreamScheme;

  if (scheme) {
    const upstream = context.upstreamScheme;
    const matches = scheme === "ws"
      ? upstream === "ws" || upstream === "wss"
      : scheme === upstream;

    if (!matches) {
      return { ok: false, reason: { code: "upstreamScheme", scheme } };
    }
  }

  return { ok: true };
}

/** 已配置但当前上下文不再提供的插件：保存前必须移除或改回可用配置。 */
export function unavailableConfigured(
  value: PluginValues,
  plugins: PluginDependency[],
  context: Pick<PluginContext, "apiKey" | "upstreamScheme" | "plane">,
): Record<string, AvailabilityReason> {
  const byName = new Map(plugins.map((plugin) => [plugin.name, plugin]));
  const result: Record<string, AvailabilityReason> = {};

  for (const name of Object.keys(value)) {
    const plugin = byName.get(name);

    if (!plugin) {
      result[name] = { code: "notOffered" };
      continue;
    }

    const availability = availabilityOf(plugin, context);

    if (!availability.ok) {
      result[name] = availability.reason;
    }
  }

  return result;
}

export function schemaDefaults(schema: PluginJsonSchema | null): PluginObject {
  let value: PluginObject = {};

  for (const property of schemaProperties(schema)) {
    if (property.default !== undefined && property.default !== null) {
      value = setPath(value, property.name, property.default);
    }
  }

  return value;
}

export function typedDefaults(fields: PluginField[]): PluginObject {
  let value: PluginObject = {};

  for (const field of fields) {
    if (field.dependsOn) {
      continue;
    }

    if (field.default === null || field.default === undefined) {
      continue;
    }

    value = setPath(value, field.name, field.default);
  }

  return value;
}

export { cleanPlugin };

export function toPluginPayload(value: PluginValues): Record<string, unknown> {
  return Object.fromEntries(
    Object.entries(value).map(([name, plugin]) => [name, cleanPlugin(plugin)]),
  );
}

export function filterByPosition<T extends { name: string; positions: string[] }>(
  items: T[],
  position: string,
): T[] {
  return items.filter((item) => item.positions.includes(position));
}
