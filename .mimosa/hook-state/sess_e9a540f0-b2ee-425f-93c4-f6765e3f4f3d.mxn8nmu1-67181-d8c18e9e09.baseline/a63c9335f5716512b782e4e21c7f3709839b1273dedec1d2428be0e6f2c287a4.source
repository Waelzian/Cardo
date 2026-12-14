import { useMemo } from "react";
import type { PluginDefinition, SchemaPlugin } from "@/shared/api/types";
import type { MessageKey } from "@/shared/i18n/messages";
import { pluginCategoryIndex, pluginCopy } from "./copy/catalog";
import type { PluginCategory } from "./copy/types";
import {
  availabilityOf,
  supportsConsumerKey,
  type AvailabilityReason,
  type PluginContext,
  type PluginValues,
} from "./pluginModel";
import { getPath } from "./pluginPaths";
import type { PluginItem } from "./pluginItem";
import type { usePluginCopy } from "./usePluginCopy";

export type PluginCandidate =
  | { kind: "typed"; definition: PluginDefinition }
  | { kind: "schema"; definition: SchemaPlugin };

type CopyApi = ReturnType<typeof usePluginCopy>;

/** 合并类型化与 schema 目录，解析文案、可用性与待处理原因。 */
export function usePluginItems({
  typed,
  schemaPlugins,
  value,
  context,
  unavailable,
  copy,
  t,
  reasonText,
}: {
  typed: PluginDefinition[];
  schemaPlugins: SchemaPlugin[];
  value: PluginValues;
  context: PluginContext;
  unavailable?: Record<string, AvailabilityReason>;
  copy: CopyApi;
  t: (key: MessageKey, vars?: Record<string, string | number>) => string;
  reasonText: (reason: AvailabilityReason) => string;
}) {
  const candidates = useMemo(() => {
    const map = new Map<string, PluginCandidate>();

    for (const definition of typed) {
      map.set(definition.name, { kind: "typed", definition });
    }

    for (const definition of schemaPlugins) {
      if (!map.has(definition.name)) {
        map.set(definition.name, { kind: "schema", definition });
      }
    }

    return [...map.values()];
  }, [typed, schemaPlugins]);

  const consumerIssues = useMemo(
    () => Object.entries(value)
      .filter(([name, plugin]) =>
        supportsConsumerKey(name)
        && getPath(plugin, "key") === "consumer_name"
        && (!(context.apiKey || context.plane === "native")
          || (getPath(plugin, "key_type") !== undefined && getPath(plugin, "key_type") !== "var")))
      .map(([name]) => name),
    [value, context.apiKey, context.plane],
  );

  const items = useMemo<PluginItem[]>(
    () => candidates.map((candidate) => {
      const name = candidate.definition.name;
      const descriptor = candidate.kind === "typed"
        ? candidate.definition
        : { name };
      const enabled = name in value;
      const availability = availabilityOf(candidate.definition, context);
      const available = candidate.definition.available !== false;
      const blocked = !enabled && (!availability.ok || !available);
      const unavailableReason = enabled ? unavailable?.[name] : undefined;
      let note: string | null = null;

      if (!available) {
        note = t("gateway.plugins.notLoaded");
      } else if (blocked) {
        note = reasonText((availability as { ok: false; reason: AvailabilityReason }).reason);
      } else if (candidate.definition.warning) {
        note = candidate.definition.warning;
      } else if (candidate.definition.requiresCredentialType
        && context.plane === "native") {
        note = t("gateway.plugins.requiresCredential", {
          type: candidate.definition.requiresCredentialType,
        });
      } else if (consumerIssues.includes(name)) {
        note = t("gateway.plugins.consumerKeyInvalid");
      } else if (unavailableReason) {
        note = reasonText(unavailableReason);
      }

      return {
        name,
        kind: candidate.kind,
        title: copy.title(descriptor),
        summary: copy.summary(descriptor),
        category: copy.category(name),
        enabled,
        blocked,
        note,
        keywords: pluginCopy[name]?.keywords ?? [],
        hasMetadata: candidate.definition.hasMetadataSchema,
      };
    }),
    [candidates, value, context, unavailable, consumerIssues, copy, reasonText, t],
  );

  const byName = useMemo(
    () => new Map(candidates.map((candidate) => [candidate.definition.name, candidate])),
    [candidates],
  );

  const enabledItems = useMemo(() => {
    const order = pluginCategoryIndex();

    return items
      .filter((item) => item.enabled)
      .sort((left, right) =>
        order[left.category as PluginCategory] - order[right.category as PluginCategory]
        || left.title.localeCompare(right.title));
  }, [items]);

  return { candidates, byName, items, enabledItems, consumerIssues };
}
