import type { PluginDefinition } from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";
import { cleanPlugin, PluginFieldInput, pluginDefaults } from "./PluginFieldInput";

export type PluginValues = Record<string, Record<string, unknown>>;

export function RouteFormPlugins({
  plugins,
  value,
  onChange,
}: {
  plugins: PluginDefinition[];
  value: PluginValues;
  onChange: (value: PluginValues) => void;
}) {
  const { t } = useI18n();

  return (
    <div className="plugin-list">
      {plugins.map((plugin) => {
        const enabled = plugin.name in value;
        const current = value[plugin.name] ?? {};

        return (
          <fieldset className="plugin-block" key={plugin.name}>
            <legend>
              <label className="check">
                <input
                  type="checkbox"
                  checked={enabled}
                  onChange={(event) => {
                    const next = { ...value };

                    if (event.target.checked) {
                      next[plugin.name] = pluginDefaults(plugin.fields);
                    } else {
                      delete next[plugin.name];
                    }

                    onChange(next);
                  }}
                />
                <span>
                  <b>{plugin.displayName}</b>{" "}
                  <span className="plugin-code">{plugin.name}</span>
                </span>
              </label>
            </legend>

            <p className="hint">{plugin.description}</p>

            {enabled ? (
              <div className="plugin-fields">
                {plugin.fields.map((field) => (
                  <PluginFieldInput
                    key={field.name}
                    plugin={plugin.name}
                    field={field}
                    value={current[field.name]}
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

      {plugins.length === 0 ? <p className="hint">{t("gateway.routes.pluginsEmpty")}</p> : null}
    </div>
  );
}

export function cleanPlugins(value: PluginValues): Record<string, unknown> {
  return Object.fromEntries(
    Object.entries(value)
      .map(([name, plugin]) => [name, cleanPlugin(plugin)] as const)
      .filter(([, plugin]) => Object.keys(plugin).length > 0),
  );
}
