import type { PluginDefinition } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Checkbox } from "@/shared/components/ui/FormControls";
import { getPath, setPath, type PluginObject } from "./pluginPaths";
import { supportsConsumerKey } from "./pluginModel";
import type { PluginJsonSchema } from "./pluginSchema";
import { TypedFieldInput } from "./TypedFieldInput";
import "./PluginWorkbench.css";

const CONSUMER_KEY = "consumer_name";

function collectUnknownFields(
  value: unknown,
  known: Set<string>,
  prefix = "",
): string[] {
  if (prefix.length > 0 && known.has(prefix)) {
    return [];
  }

  if (value && typeof value === "object" && !Array.isArray(value)) {
    return Object.entries(value).flatMap(([key, child]) =>
      collectUnknownFields(child, known, prefix.length === 0 ? key : `${prefix}.${key}`));
  }

  return prefix.length > 0 ? [prefix] : [];
}

/** 类型化插件的表单；条件字段收进“高级字段”，避免一次铺开十几个连接参数。 */
export function PluginTypedForm({
  plugin,
  value,
  onChange,
  onFieldError,
  schema,
  apiKey,
}: {
  plugin: PluginDefinition;
  value: PluginObject;
  onChange: (value: PluginObject) => void;
  onFieldError: (fieldName: string, message: string | null) => void;
  schema: PluginJsonSchema | null;
  apiKey: boolean;
}) {
  const { t } = useI18n();
  const supported = supportsConsumerKey(plugin.name);
  const consumerKey = supported && getPath(value, "key") === CONSUMER_KEY;
  const keyType = getPath(value, "key_type");
  const invalidKeyType = consumerKey && keyType !== undefined && keyType !== "var";
  const hidden = consumerKey ? new Set(["key", "key_type"]) : new Set<string>();

  const toggleConsumerKey = (enabled: boolean) => {
    if (enabled) {
      onChange(setPath(setPath(value, "key", CONSUMER_KEY), "key_type", "var"));
      return;
    }

    onChange(setPath(setPath(value, "key", undefined), "key_type", undefined));
  };

  const visibleFields = plugin.fields.filter((field) => {
    if (!field.dependsOn) {
      return true;
    }

    return field.dependsOnValues?.includes(String(getPath(value, field.dependsOn) ?? ""));
  });

  const primaryFields = visibleFields.filter((field) => !field.dependsOn && !hidden.has(field.name));
  const dependentFields = visibleFields.filter((field) => field.dependsOn && !hidden.has(field.name));
  const dependentConditions = [
    ...new Set(
      dependentFields.map((field) =>
        `${field.dependsOn} = ${String(getPath(value, field.dependsOn ?? "") ?? "")}`),
    ),
  ];

  const unknownFields = collectUnknownFields(
    value,
    new Set(plugin.fields.map((field) => field.name)),
  );

  const updateField = (fieldName: string, next: unknown) => {
    let updated = setPath(value, fieldName, next);

    for (const candidate of plugin.fields) {
      if (candidate.dependsOn === fieldName
        && !candidate.dependsOnValues?.includes(String(next ?? ""))) {
        updated = setPath(updated, candidate.name, undefined);
      }
    }

    onChange(updated);
  };

  const renderField = (field: PluginDefinition["fields"][number]) => (
    <TypedFieldInput
      key={field.name}
      plugin={plugin.name}
      field={field}
      value={getPath(value, field.name)}
      schema={schema}
      secretFields={plugin.secretFields}
      onJsonError={(message) => onFieldError(field.name, message)}
      onChange={(fieldValue) => updateField(field.name, fieldValue)}
    />
  );

  return (
    <>
      {supported && apiKey ? (
        <>
          <label className="f-check-option">
            <Checkbox
              checked={consumerKey}
              onChange={(event) => toggleConsumerKey(event.target.checked)}
            />
            <span>{t("gateway.plugins.consumerKeyShortcut")}</span>
          </label>
          <p className="f-plugin-hint">{t("gateway.plugins.consumerKeyHint")}</p>
        </>
      ) : null}

      {consumerKey ? (
        <p className="f-plugin-note">
          {t("gateway.plugins.consumerKeyActive")}
          {!apiKey ? ` · ${t("gateway.plugins.consumerKeyInvalid")}` : ""}
        </p>
      ) : null}

      {invalidKeyType ? (
        <p className="f-plugin-note">{t("gateway.plugins.consumerKeyTypeInvalid")}</p>
      ) : null}

      {unknownFields.length > 0 ? (
        <p className="f-plugin-note">
          {t("gateway.plugins.extraFields", { count: unknownFields.length })}
        </p>
      ) : null}

      <div className="f-plugin-form-grid">{primaryFields.map(renderField)}</div>

      {dependentFields.length > 0 ? (
        <details className="f-plugin-advanced">
          <summary>
            <span className="f-plugin-advanced-title">
              {t("gateway.plugins.advancedGroup")}
            </span>
            <code className="f-plugin-code">{dependentConditions.join(" · ")}</code>
          </summary>
          <div className="f-plugin-form-grid">{dependentFields.map(renderField)}</div>
        </details>
      ) : null}
    </>
  );
}
