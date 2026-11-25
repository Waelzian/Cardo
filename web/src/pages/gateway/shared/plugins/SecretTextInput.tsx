import type { ReactNode } from "react";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { isSecretMarker } from "./pluginPaths";
import { useSecretClear } from "./pluginWorkbenchContext";

/**
 * 密钥字段：已配置时只显示占位与状态，不暴露后端 marker；
 * 留空保存由后端保持原值，"清除"会显式删除该密钥（保存后生效）。
 */
export function SecretTextInput({
  id,
  label,
  labelCode,
  hint,
  value,
  onChange,
  clearKey,
  canClear = true,
  error,
}: {
  id: string;
  label: string;
  labelCode?: string;
  hint?: ReactNode;
  value: unknown;
  onChange: (value: unknown) => void;
  clearKey?: string;
  canClear?: boolean;
  error?: string | null;
}) {
  const { t } = useI18n();
  const clear = useSecretClear();
  const configured = isSecretMarker(value);
  const cleared = clearKey ? clear?.isCleared(clearKey) === true : false;
  const text = configured || cleared || value === undefined || value === null
    ? ""
    : typeof value === "string"
      ? value
      : String(value);

  const trailing = clearKey && clear ? (
    cleared ? (
      <span className="field-label-actions">
        <span className="tag tag--dim">{t("gateway.plugins.secretCleared")}</span>
        <button
          type="button"
          className="btn btn-ghost btn-small"
          onClick={() => clear.undo(clearKey)}
        >
          {t("gateway.plugins.secretClearUndo")}
        </button>
      </span>
    ) : configured && canClear ? (
      <span className="field-label-actions">
        <span className="tag tag--dim">{t("gateway.plugins.secretConfigured")}</span>
        <button
          type="button"
          className="btn btn-ghost btn-small"
          onClick={() => clear.clear(clearKey, value)}
        >
          {t("gateway.plugins.secretClear")}
        </button>
      </span>
    ) : configured ? (
      <span className="tag tag--dim">{t("gateway.plugins.secretConfigured")}</span>
    ) : null
  ) : configured ? (
    <span className="tag tag--dim">{t("gateway.plugins.secretConfigured")}</span>
  ) : null;

  return (
    <Field
      label={label}
      labelCode={labelCode}
      htmlFor={id}
      error={error}
      hint={hint ?? (cleared ? t("gateway.plugins.secretClearHint") : t("gateway.plugins.secretHint"))}
      trailing={trailing}
    >
      <div className="field">
        <input
          id={id}
          type="password"
          autoComplete="new-password"
          value={text}
          placeholder={
            cleared
              ? t("gateway.plugins.secretClearedPlaceholder")
              : configured
                ? t("gateway.plugins.secretKeep")
                : undefined
          }
          onChange={(event) => {
            const next = event.target.value;

            if (clearKey && clear?.isCleared(clearKey)) {
              clear.undo(clearKey);
            }

            onChange(next.length === 0 ? undefined : next);
          }}
        />
      </div>
    </Field>
  );
}
