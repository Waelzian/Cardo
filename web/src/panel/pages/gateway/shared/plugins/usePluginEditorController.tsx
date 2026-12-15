import { useEffect, useState } from "react";
import type { PluginDefinition, SchemaPlugin } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { summarizePlugin } from "./pluginSummary";
import {
  schemaDefaults,
  typedDefaults,
  type AvailabilityReason,
  type PluginContext,
  type PluginValues,
} from "./pluginModel";
import type { PluginObject } from "./pluginPaths";
import type { PluginJsonSchema } from "./pluginSchema";
import type { PluginItem } from "./pluginItem";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginItems } from "./usePluginItems";
import { usePluginReasonText } from "./pluginReason";
import { usePluginEditorErrors } from "./usePluginEditorErrors";
import { usePluginSecretClear } from "./usePluginSecretClear";

export type PluginEditorProps = {
  typed: PluginDefinition[];
  schemaPlugins: SchemaPlugin[];
  schemas: Record<string, PluginJsonSchema | null>;
  value: PluginValues;
  onChange: (value: PluginValues) => void;
  onJsonErrorChange?: (hasErrors: boolean) => void;
  context: PluginContext;
  unavailable?: Record<string, AvailabilityReason>;
  catalog?: { loading?: boolean; error?: string | null; probed?: boolean };
  emptyLabel?: string;
  /** 服务端字段错误：键为 `插件.字段` 或纯插件名。 */
  serverErrors?: Record<string, string[]> | null;
  /** 显式清除的密钥路径（`插件.字段`）。 */
  onClearSecretsChange?: (paths: string[]) => void;
};

const STACK_TITLE_KEYS: Record<string, MessageKey> = {
  route: "gateway.plugins.stackRoute",
  stream: "gateway.plugins.stackStream",
  global: "gateway.plugins.stackGlobal",
  consumer_group: "gateway.plugins.stackGroup",
};

export function usePluginEditorController({
  typed,
  schemaPlugins,
  schemas,
  value,
  onChange,
  onJsonErrorChange,
  context,
  unavailable,
  emptyLabel,
  serverErrors,
  onClearSecretsChange,
}: PluginEditorProps) {
  const { t } = useI18n();
  const copy = usePluginCopy();
  const reasonText = usePluginReasonText();
  const [openName, setOpenName] = useState<string | null>(null);
  const [focusName, setFocusName] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const [dragging, setDragging] = useState<string | null>(null);
  const [jsonErrors, setJsonErrors] = useState<Record<string, string | null>>({});
  const { setClearedSecrets, secretClear } = usePluginSecretClear(onClearSecretsChange);
  const [dismissed, setDismissed] = useState<Set<string>>(new Set());

  useEffect(() => {
    setDismissed(new Set());
  }, [serverErrors]);

  useEffect(() => {
    const first = Object.keys(serverErrors ?? {})[0];

    if (first) {
      setOpenName(first.split(".")[0]);
    }
  }, [serverErrors]);

  const { byName, items, enabledItems, consumerIssues } = usePluginItems({
    typed,
    schemaPlugins,
    value,
    context,
    unavailable,
    copy,
    t,
    reasonText,
  });

  const { serverFieldErrors, pluginErrors, hasErrors, attention } = usePluginEditorErrors({
    serverErrors,
    jsonErrors,
    consumerIssues,
    unavailable,
    dismissed,
  });

  useEffect(() => {
    onJsonErrorChange?.(hasErrors);
  }, [hasErrors, onJsonErrorChange]);

  useEffect(() => {
    if (!focusName) {
      return;
    }

    document.getElementById(`plugin-block-${focusName}`)?.focus();
    setFocusName(null);
  }, [focusName]);

  const report = (key: string, message: string | null) => {
    setJsonErrors((current) => {
      if ((current[key] ?? null) === message) {
        return current;
      }

      return { ...current, [key]: message };
    });
  };

  const clear = (pluginName: string) => {
    setJsonErrors((current) =>
      Object.fromEntries(
        Object.entries(current).filter(([key]) => !key.startsWith(`${pluginName}::`)),
      ),
    );
  };

  const add = (name: string) => {
    const item = items.find((entry) => entry.name === name);
    const candidate = byName.get(name);

    if (!item || !candidate || item.enabled || item.blocked) {
      return;
    }

    onChange({
      ...value,
      [name]: candidate.kind === "typed"
        ? typedDefaults(candidate.definition.fields)
        : schemaDefaults(schemas[name] ?? null),
    });
    setOpenName(name);
    setFocusName(name);
    setAnnouncement(t("gateway.plugins.added", { name: item.title }));
  };

  const remove = (name: string) => {
    const next = { ...value };
    delete next[name];
    clear(name);
    setDismissed((current) => new Set(current).add(name));
    setClearedSecrets((current) =>
      Object.fromEntries(
        Object.entries(current).filter(([key]) => !key.startsWith(`${name}.`)),
      ));
    onChange(next);

    if (openName === name) {
      setOpenName(null);
    }

    const index = enabledItems.findIndex((item) => item.name === name);
    const neighbour = enabledItems[index + 1] ?? enabledItems[index - 1];

    if (neighbour) {
      setFocusName(neighbour.name);
    } else {
      document.getElementById("plugin-shelf-search")?.focus();
    }

    setAnnouncement(t("gateway.plugins.removed", { name: copy.title({ name }) }));
  };

  const setPlugin = (name: string, plugin: PluginObject) => {
    setDismissed((current) => new Set(current).add(name));
    onChange({ ...value, [name]: plugin });
  };

  return {
    t,
    copy,
    byName,
    jsonErrors,
    items,
    enabledItems,
    openName,
    setOpenName,
    attention,
    pluginErrors,
    dragging,
    setDragging,
    announcement,
    serverFieldErrors,
    secretClear,
    unavailableEntries: Object.entries(unavailable ?? {}),
    stackTitle: t(STACK_TITLE_KEYS[context.position] ?? "gateway.plugins.stackRoute"),
    shelfEmptyLabel: emptyLabel ?? t("gateway.plugins.empty"),
    errorOf: (item: PluginItem) => pluginErrors[item.name] ?? null,
    summaryOf: (item: PluginItem) =>
      summarizePlugin(value[item.name] ?? {}, (field) => copy.fieldLabel(item.name, field).label),
    add,
    remove,
    report,
    setPlugin,
    removeUnavailable: () =>
      onChange(Object.fromEntries(
        Object.entries(value).filter(([name]) => !(name in (unavailable ?? {}))),
      )),
    handleDrop: (name: string) => {
      setDragging(null);
      add(name);
    },
  };
}
