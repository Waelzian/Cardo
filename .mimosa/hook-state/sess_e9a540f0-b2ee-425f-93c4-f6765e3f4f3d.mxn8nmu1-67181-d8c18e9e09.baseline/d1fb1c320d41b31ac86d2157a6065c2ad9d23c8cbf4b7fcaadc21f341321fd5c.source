import { useI18n } from "@/shared/i18n/I18nProvider";
import { JsonTextInput } from "./JsonTextInput";
import { SchemaFields } from "./SchemaFields";
import { PluginTypedForm } from "./PluginTypedForm";
import type { PluginJsonSchema } from "./pluginSchema";
import { stripSecretMarkers, type PluginObject } from "./pluginPaths";
import type { PluginCandidate } from "./usePluginItems";

export function PluginFormFields({
  candidate,
  current,
  schema,
  apiKey,
  onChange,
  onFieldError,
}: {
  candidate: PluginCandidate;
  current: PluginObject;
  schema: PluginJsonSchema | null;
  apiKey: boolean;
  onChange: (next: PluginObject) => void;
  onFieldError: (field: string, message: string | null) => void;
}) {
  return candidate.kind === "typed" ? (
    <PluginTypedForm
      plugin={candidate.definition}
      value={current}
      schema={schema}
      apiKey={apiKey}
      onChange={onChange}
      onFieldError={onFieldError}
    />
  ) : (
    <SchemaFields
      plugin={candidate.definition.name}
      schema={schema}
      value={current}
      secretFields={candidate.definition.secretFields}
      onChange={onChange}
      onJsonError={onFieldError}
    />
  );
}

export function PluginJsonFields({
  itemName,
  candidate,
  current,
  clientError,
  fieldErrors,
  onChange,
  onReport,
}: {
  itemName: string;
  candidate: PluginCandidate | undefined;
  current: PluginObject;
  clientError: string | null;
  fieldErrors: { field: string; message: string }[];
  onChange: (next: PluginObject) => void;
  onReport: (key: string, message: string | null) => void;
}) {
  const { t } = useI18n();
  const secretFields = candidate?.definition.secretFields ?? [];
  const errors = clientError
    ? [{ field: "__json", message: clientError }, ...fieldErrors]
    : fieldErrors;

  return (
    <>
      <JsonTextInput
        id={`plugin-${itemName}-json`}
        label={t("gateway.plugins.rawConfig")}
        hint={t("gateway.plugins.rawConfigHint")}
        value={stripSecretMarkers(current, secretFields)}
        rows={Math.max(6, Object.keys(current).length + 3)}
        errors={errors}
        onChange={(next) => {
          if (next && typeof next === "object" && !Array.isArray(next)) {
            onChange(next as PluginObject);
            onReport(`${itemName}::__json`, null);
            return;
          }

          onChange({});
          onReport(`${itemName}::__json`, t("gateway.plugins.invalidObject"));
        }}
        onError={(message) => onReport(`${itemName}::__json`, message)}
      />
      {secretFields.length > 0 ? (
        <p className="f-plugin-hint">{t("gateway.plugins.jsonSecretHint")}</p>
      ) : null}
    </>
  );
}
