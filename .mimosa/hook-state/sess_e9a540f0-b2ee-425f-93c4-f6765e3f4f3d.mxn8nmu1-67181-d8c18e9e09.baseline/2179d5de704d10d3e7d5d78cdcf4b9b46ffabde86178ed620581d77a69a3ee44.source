import { useI18n } from "@/shared/i18n/I18nProvider";
import { schemaProperties, type PluginJsonSchema } from "./pluginSchema";
import { SchemaPropertyList } from "./SchemaField";
import { JsonTextInput } from "./JsonTextInput";
import "./PluginWorkbench.css";

export function SchemaFields({
  plugin,
  schema,
  value,
  onChange,
  onJsonError,
  secretFields = [],
}: {
  plugin: string;
  schema: PluginJsonSchema | null;
  value: Record<string, unknown>;
  onChange: (value: Record<string, unknown>) => void;
  onJsonError?: (fieldName: string, message: string | null) => void;
  secretFields?: string[];
}) {
  const { t } = useI18n();
  const properties = schemaProperties(schema);

  if (!schema || properties.length === 0) {
    return (
      <JsonTextInput
        id={`schema-${plugin}-raw`}
        label={t("gateway.plugins.rawConfig")}
        hint={t("gateway.plugins.rawConfigHint")}
        value={value}
        rows={6}
        onChange={(next) => {
          if (next && typeof next === "object" && !Array.isArray(next)) {
            onChange(next as Record<string, unknown>);
          } else {
            onChange({});
          }
        }}
        onError={(message) => onJsonError?.("__raw", message)}
      />
    );
  }

  return (
    <div className="f-plugin-form-grid">
      <SchemaPropertyList
        plugin={plugin}
        root={schema}
        schema={schema}
        basePath=""
        value={value}
        onChange={onChange}
        onJsonError={onJsonError}
        secrets={new Set(secretFields)}
      />
    </div>
  );
}
