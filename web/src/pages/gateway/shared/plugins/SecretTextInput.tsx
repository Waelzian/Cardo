import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { isSecretMarker } from "./pluginPaths";

/**
 * 密钥字段：已配置时只显示占位与状态，不暴露后端 marker；
 * 留空保存由后端保持原值，清除密钥需要移除插件后重新添加。
 */
export function SecretTextInput({
  id,
  label,
  hint,
  value,
  onChange,
}: {
  id: string;
  label: string;
  hint?: string;
  value: unknown;
  onChange: (value: unknown) => void;
}) {
  const { t } = useI18n();
  const configured = isSecretMarker(value);
  const text = configured || value === undefined || value === null
    ? ""
    : typeof value === "string"
      ? value
      : String(value);

  return (
    <Field
      label={label}
      htmlFor={id}
      hint={hint ?? t("gateway.plugins.secretHint")}
      trailing={
        configured ? (
          <span className="tag tag--dim">{t("gateway.plugins.secretConfigured")}</span>
        ) : null
      }
    >
      <div className="field">
        <input
          id={id}
          type="password"
          autoComplete="new-password"
          value={text}
          placeholder={configured ? t("gateway.plugins.secretKeep") : undefined}
          onChange={(event) =>
            onChange(event.target.value.length === 0 ? undefined : event.target.value)
          }
        />
      </div>
    </Field>
  );
}
