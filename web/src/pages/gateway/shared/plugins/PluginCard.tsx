import { useState, type ReactNode } from "react";
import { useI18n } from "@/i18n/I18nProvider";
import { JsonTextInput } from "./JsonTextInput";

export type PluginEditMode = "form" | "json";

/**
 * 单个插件卡片：启用、表单/JSON 切换、说明与依赖提示。
 * 表单与 JSON 由调用方提供，卡片只负责一致的头部与外壳。
 */
export function PluginCard({
  name,
  title,
  description,
  enabled,
  blocked,
  note,
  hasMetadataSchema,
  secretFields,
  jsonValue,
  renderForm,
  onToggle,
  onJsonChange,
  onJsonError,
}: {
  name: string;
  title: string;
  description: string;
  enabled: boolean;
  blocked?: boolean;
  note?: string | null;
  hasMetadataSchema: boolean;
  secretFields: string[];
  jsonValue: Record<string, unknown>;
  renderForm: () => ReactNode;
  onToggle: (enabled: boolean) => void;
  onJsonChange: (next: unknown) => void;
  onJsonError: (message: string | null) => void;
}) {
  const { t } = useI18n();
  const [mode, setMode] = useState<PluginEditMode>("form");

  return (
    <fieldset className={`plugin-block${enabled ? " plugin-block--on" : ""}`}>
      <legend>
        <label className="check">
          <input
            type="checkbox"
            checked={enabled}
            disabled={blocked}
            onChange={(event) => onToggle(event.target.checked)}
          />
          <span>
            <b>{title}</b> <span className="plugin-code">{name}</span>
          </span>
        </label>

        {enabled ? (
          <span className="plugin-block-actions">
            <span className="plugin-mode" role="group" aria-label={t("gateway.plugins.modeLabel")}>
              <button
                type="button"
                className="plugin-mode-btn"
                aria-pressed={mode === "form"}
                onClick={() => setMode("form")}
              >
                {t("gateway.plugins.modeForm")}
              </button>
              <button
                type="button"
                className="plugin-mode-btn"
                aria-pressed={mode === "json"}
                onClick={() => setMode("json")}
              >
                {t("gateway.plugins.modeJson")}
              </button>
            </span>
            <span className="tag tag--dim">{t("gateway.plugins.enabledTag")}</span>
          </span>
        ) : null}
      </legend>

      <p className="hint">
        {description}
        {hasMetadataSchema ? ` · ${t("gateway.plugins.metadataPartial")}` : ""}
      </p>

      {note ? <p className="plugin-note">{note}</p> : null}

      {enabled ? (
        <div className="plugin-fields">
          {mode === "form" ? (
            renderForm()
          ) : (
            <>
              <JsonTextInput
                id={`plugin-${name}-json`}
                label={t("gateway.plugins.rawConfig")}
                hint={t("gateway.plugins.rawConfigHint")}
                value={jsonValue}
                rows={Math.max(6, Object.keys(jsonValue).length + 3)}
                onChange={onJsonChange}
                onError={onJsonError}
              />
              {secretFields.length > 0 ? (
                <p className="hint">{t("gateway.plugins.jsonSecretHint")}</p>
              ) : null}
            </>
          )}
        </div>
      ) : null}
    </fieldset>
  );
}
