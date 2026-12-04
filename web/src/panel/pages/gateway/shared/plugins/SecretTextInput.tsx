import type { ReactNode } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/components/ui/Button";
import { FieldFrame, Input } from "@/shared/components/ui/FormControls";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { isSecretMarker } from "./pluginPaths";
import { useSecretClear } from "./pluginWorkbenchContext";
import "./PluginWorkbench.css";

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
      <>
        <StatusBadge>{t("gateway.plugins.secretCleared")}</StatusBadge>
        <Button
          size="small"
          variant="quiet"
          onClick={() => clear.undo(clearKey)}
        >
          {t("gateway.plugins.secretClearUndo")}
        </Button>
      </>
    ) : configured && canClear ? (
      <>
        <StatusBadge>{t("gateway.plugins.secretConfigured")}</StatusBadge>
        <Button
          size="small"
          variant="quiet"
          onClick={() => clear.clear(clearKey, value)}
        >
          {t("gateway.plugins.secretClear")}
        </Button>
      </>
    ) : configured ? (
      <StatusBadge>{t("gateway.plugins.secretConfigured")}</StatusBadge>
    ) : null
  ) : configured ? (
    <StatusBadge>{t("gateway.plugins.secretConfigured")}</StatusBadge>
  ) : null;

  return (
    <FieldFrame
      label={label}
      labelCode={labelCode}
      id={id}
      error={error}
      hint={hint ?? (cleared ? t("gateway.plugins.secretClearHint") : t("gateway.plugins.secretHint"))}
      trailing={trailing}
    >
      <Input
        id={id}
        type="password"
        autoComplete="new-password"
        value={text}
        aria-invalid={error ? true : undefined}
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
    </FieldFrame>
  );
}
