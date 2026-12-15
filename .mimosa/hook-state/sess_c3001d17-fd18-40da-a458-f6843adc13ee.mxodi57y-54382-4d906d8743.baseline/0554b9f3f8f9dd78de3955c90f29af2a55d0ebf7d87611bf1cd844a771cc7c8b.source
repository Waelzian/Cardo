import type { PluginField } from "@/shared/api/types";
import type { ReactNode } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { FieldFrame, Input } from "@/shared/components/ui/FormControls";

function describedBy(id: string, hint: boolean, error: boolean): string | undefined {
  const ids = [hint ? `${id}-hint` : null, error ? `${id}-error` : null].filter(Boolean);
  return ids.length > 0 ? ids.join(" ") : undefined;
}

/** 类型化插件里的文本、数字、变量与逗号列表控件。 */
export function TypedTextControl({
  id,
  label,
  labelCode,
  field,
  value,
  onChange,
  hint,
  error,
  span,
}: {
  id: string;
  label: string;
  labelCode?: string;
  field: PluginField;
  value: unknown;
  onChange: (value: unknown) => void;
  hint?: ReactNode;
  error: string | null;
  span: string;
}) {
  const { t } = useI18n();
  const described = describedBy(id, Boolean(hint), Boolean(error));

  if (field.type === "number_or_variable") {
    const text = typeof value === "number" || typeof value === "string" ? String(value) : "";
    return (
      <FieldFrame
        label={label}
        labelCode={labelCode}
        htmlFor={id}
        hint={hint}
        error={error}
        className={span}
      >
        <Input
          id={id}
          value={text}
          placeholder={t("gateway.plugins.numberOrVariable")}
          aria-describedby={described}
          aria-invalid={error ? true : undefined}
          onChange={(event) => {
            const next = event.target.value;

            if (next.trim().length === 0) {
              onChange(undefined);
              return;
            }

            onChange(/^-?\d+(\.\d+)?$/.test(next.trim()) ? Number(next) : next);
          }}
        />
      </FieldFrame>
    );
  }

  if (field.type === "string_list_or_wildcard") {
    const text = value === "*" ? "*" : Array.isArray(value) ? value.join(", ") : "";
    return (
      <FieldFrame
        label={label}
        labelCode={labelCode}
        htmlFor={id}
        hint={hint ?? t("gateway.plugins.wildcardHint")}
        error={error}
        className={span}
      >
        <Input
          id={id}
          value={text}
          placeholder="*"
          aria-describedby={described}
          aria-invalid={error ? true : undefined}
          onChange={(event) => {
            const next = event.target.value.trim();

            if (next.length === 0) {
              onChange(undefined);
              return;
            }

            if (next === "*") {
              onChange("*");
              return;
            }

            onChange(
              next
                .split(",")
                .map((item) => item.trim())
                .filter(Boolean),
            );
          }}
        />
      </FieldFrame>
    );
  }

  if (field.type === "string_list" || field.type === "int_list") {
    const text = Array.isArray(value) ? value.join(", ") : "";

    return (
      <FieldFrame
        label={label}
        labelCode={labelCode}
        htmlFor={id}
        hint={hint}
        error={error}
        className={span}
      >
        <Input
          id={id}
          value={text}
          placeholder="a, b, c"
          aria-describedby={described}
          aria-invalid={error ? true : undefined}
          onChange={(event) =>
            onChange(
              event.target.value
                .split(",")
                .map((item) => item.trim())
                .filter(Boolean)
                .map((item) => (field.type === "int_list" ? Number(item) : item)),
            )}
        />
      </FieldFrame>
    );
  }

  const numeric = field.type === "number" || field.type === "integer";
  const textValue = typeof value === "number" || typeof value === "string" ? String(value) : "";

  return (
    <FieldFrame
      label={label}
      labelCode={labelCode}
      htmlFor={id}
      hint={hint}
      error={error}
      className={span}
    >
      <Input
        id={id}
        type={numeric ? "number" : "text"}
        step={field.type === "integer" ? 1 : "any"}
        min={field.min ?? undefined}
        max={field.max ?? undefined}
        value={textValue}
        aria-describedby={described}
        aria-invalid={error ? true : undefined}
        onChange={(event) => {
          if (!numeric) {
            onChange(event.target.value);
            return;
          }

          onChange(event.target.value === "" ? undefined : Number(event.target.value));
        }}
      />
    </FieldFrame>
  );
}
