import { useEffect, useState } from "react";
import type { PluginDefinition, SchemaPlugin } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { PluginFormFields, PluginJsonFields } from "./PluginEditorFields";
import { PluginShelf } from "./PluginShelf";
import { PluginStack } from "./PluginStack";
import { PluginUnavailableAlert } from "./PluginUnavailableAlert";
import "./PluginWorkbench.css";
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
import { summarizePlugin } from "./pluginSummary";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginItems } from "./usePluginItems";
import { usePluginReasonText } from "./pluginReason";
import {
  PluginFieldErrorProvider,
  PluginSecretClearProvider,
} from "./pluginWorkbenchContext";
import { usePluginEditorErrors } from "./usePluginEditorErrors";
import { usePluginSecretClear } from "./usePluginSecretClear";

export { toPluginPayload } from "./pluginModel";

const STACK_TITLE_KEYS: Record<string, MessageKey> = {
  route: "gateway.plugins.stackRoute",
  stream: "gateway.plugins.stackStream",
  global: "gateway.plugins.stackGlobal",
  consumer_group: "gateway.plugins.stackGroup",
};

/**
 * 插件工作台：左侧货架按类别归置，右侧是当前配置的积木堆叠。
 * 拖拽或点击添加，一次只展开一块；文案统一走 usePluginCopy。
 */
export function PluginEditor({
  typed,
  schemaPlugins,
  schemas,
  value,
  onChange,
  onJsonErrorChange,
  context,
  unavailable,
  catalog,
  emptyLabel,
  serverErrors,
  onClearSecretsChange,
}: {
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
}) {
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

  const renderForm = (item: PluginItem) => {
    const candidate = byName.get(item.name);

    if (!candidate) {
      return null;
    }

    return (
      <PluginFormFields
        candidate={candidate}
        current={value[item.name] ?? {}}
        schema={schemas[item.name] ?? null}
        apiKey={context.apiKey}
        onChange={(next) => setPlugin(item.name, next)}
        onFieldError={(field, message) => report(`${item.name}::${field}`, message)}
      />
    );
  };

  const renderJson = (item: PluginItem) => {
    const candidate = byName.get(item.name);
    const clientError = jsonErrors[`${item.name}::__json`] ?? null;
    const fieldErrors = Object.entries(serverFieldErrors)
      .filter(([key]) => key.startsWith(`${item.name}.`))
      .map(([key, message]) => ({
        field: key.slice(item.name.length + 1),
        message,
      }));

    return (
      <PluginJsonFields
        itemName={item.name}
        candidate={candidate}
        current={value[item.name] ?? {}}
        clientError={clientError}
        fieldErrors={fieldErrors}
        onChange={(next) => setPlugin(item.name, next)}
        onReport={(key, message) => report(key, message)}
      />
    );
  };

  const unavailableEntries = Object.entries(unavailable ?? {});

  return (
    <PluginSecretClearProvider value={secretClear}>
      <PluginFieldErrorProvider errors={serverFieldErrors}>
        <div className="f-plugin-workbench">
          <PluginUnavailableAlert
            entries={unavailableEntries}
            onRemove={() =>
              onChange(Object.fromEntries(
                Object.entries(value).filter(([name]) => !(name in (unavailable ?? {}))),
              ))}
          />

          <div className="f-plugin-panes">
            <PluginShelf
              items={items}
              onAdd={add}
              onDragStart={setDragging}
              onDragEnd={() => setDragging(null)}
              catalog={catalog}
              emptyLabel={emptyLabel ?? t("gateway.plugins.empty")}
            />

            <PluginStack
              title={t(STACK_TITLE_KEYS[context.position] ?? "gateway.plugins.stackRoute")}
              items={enabledItems}
              openName={openName}
              attention={attention}
              errorOf={(item) => pluginErrors[item.name] ?? null}
              summaryOf={(item) =>
                summarizePlugin(
                  value[item.name] ?? {},
                  (field) => copy.fieldLabel(item.name, field).label,
                )}
              onToggle={(name) => setOpenName((current) => (current === name ? null : name))}
              onRemove={remove}
              onDrop={(name) => {
                setDragging(null);
                add(name);
              }}
              dragging={dragging}
              renderForm={renderForm}
              renderJson={renderJson}
              emptyHint={t("gateway.plugins.stackEmptyHint")}
            />
          </div>

          <p className="sr-only" role="status" aria-live="polite">
            {announcement}
          </p>
        </div>
      </PluginFieldErrorProvider>
    </PluginSecretClearProvider>
  );
}
