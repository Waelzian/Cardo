import { useEffect, useMemo, useState } from "react";
import type { PluginDefinition, SchemaPlugin } from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";
import { SchemaFields } from "./SchemaFields";
import { TypedFieldInput } from "./TypedFieldInput";
import {
  cleanPlugin,
  schemaDefaults,
  typedDefaults,
  type PluginJsonSchema,
  type PluginValues,
} from "./pluginModel";

export function PluginEditor({
  typed,
  schemaPlugins,
  schemas,
  value,
  onChange,
  onJsonErrorChange,
  emptyLabel,
}: {
  typed: PluginDefinition[];
  schemaPlugins: SchemaPlugin[];
  schemas: Record<string, PluginJsonSchema | null>;
  value: PluginValues;
  onChange: (value: PluginValues) => void;
  onJsonErrorChange?: (hasErrors: boolean) => void;
  emptyLabel?: string;
}) {
  const { t } = useI18n();
  const [jsonErrors, setJsonErrors] = useState<Record<string, string | null>>({});
  const hasErrors = useMemo(
    () => Object.values(jsonErrors).some((message) => Boolean(message)),
    [jsonErrors],
  );

  useEffect(() => {
    onJsonErrorChange?.(hasErrors);
  }, [hasErrors, onJsonErrorChange]);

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

  const toggle = (name: string, enabled: boolean, defaults: Record<string, unknown>) => {
    const next = { ...value };

    if (enabled) {
      next[name] = defaults;
    } else {
      delete next[name];
      clear(name);
    }

    onChange(next);
  };

  return (
    <div className="plugin-list">
      {typed.map((plugin) => {
        const enabled = plugin.name in value;
        const current = value[plugin.name] ?? {};

        return (
          <fieldset className="plugin-block" key={plugin.name}>
            <legend>
              <label className="check">
                <input
                  type="checkbox"
                  checked={enabled}
                  onChange={(event) =>
                    toggle(plugin.name, event.target.checked, typedDefaults(plugin.fields))
                  }
                />
                <span>
                  <b>{plugin.displayName}</b>{" "}
                  <span className="plugin-code">{plugin.name}</span>
                </span>
              </label>
            </legend>

            <p className="hint">
              {plugin.description}
              {plugin.hasMetadataSchema ? ` · ${t("gateway.plugins.metadataPartial")}` : ""}
            </p>

            {enabled ? (
              <div className="plugin-fields">
                {plugin.fields.map((field) => (
                  <TypedFieldInput
                    key={field.name}
                    plugin={plugin.name}
                    field={field}
                    value={current[field.name]}
                    onJsonError={(message) => report(`${plugin.name}::${field.name}`, message)}
                    onChange={(fieldValue) =>
                      onChange({
                        ...value,
                        [plugin.name]: { ...current, [field.name]: fieldValue },
                      })
                    }
                  />
                ))}
              </div>
            ) : null}
          </fieldset>
        );
      })}

      {schemaPlugins.map((plugin) => {
        const enabled = plugin.name in value;
        const current = value[plugin.name] ?? {};
        const schema = schemas[plugin.name] ?? null;

        return (
          <fieldset className="plugin-block" key={`schema-${plugin.name}`}>
            <legend>
              <label className="check">
                <input
                  type="checkbox"
                  checked={enabled}
                  onChange={(event) =>
                    toggle(plugin.name, event.target.checked, schemaDefaults(schema))
                  }
                />
                <span>
                  <b>{plugin.name}</b>{" "}
                  <span className="plugin-code">{t("gateway.plugins.schemaDriven")}</span>
                </span>
              </label>
            </legend>

            <p className="hint">
              {schema?.description ?? t("gateway.plugins.schemaHint")}
              {plugin.hasMetadataSchema ? ` · ${t("gateway.plugins.metadataPartial")}` : ""}
            </p>

            {enabled ? (
              <div className="plugin-fields">
                <SchemaFields
                  plugin={plugin.name}
                  schema={schema}
                  value={current}
                  onJsonError={(fieldName, message) =>
                    report(`${plugin.name}::${fieldName}`, message)
                  }
                  onChange={(next) => onChange({ ...value, [plugin.name]: next })}
                />
              </div>
            ) : null}
          </fieldset>
        );
      })}

      {typed.length === 0 && schemaPlugins.length === 0 ? (
        <p className="hint">{emptyLabel ?? t("gateway.plugins.empty")}</p>
      ) : null}
    </div>
  );
}

/** Backend-facing payload: every enabled plugin stays present, even with empty config. */
export function toPluginPayload(value: PluginValues): Record<string, unknown> {
  return Object.fromEntries(
    Object.entries(value).map(([name, plugin]) => [name, cleanPlugin(plugin)]),
  );
}
