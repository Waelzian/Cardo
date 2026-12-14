import { useState } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/components/ui/Button";
import { FieldFrame, Textarea } from "@/shared/components/ui/FormControls";
import type { ReactNode } from "react";
import "./PluginWorkbench.css";

export type JsonFieldError = { field: string; message: string };

const VISIBLE_ERRORS = 5;

/**
 * Free-form JSON field. The text stays local so typing does not reformat the
 * value on every keystroke; invalid JSON is reported upward and blocks saving.
 * Server-side field errors are listed under the textarea because a JSON blob
 * cannot carry per-line markers reliably.
 */
export function JsonTextInput({
  id,
  label,
  labelCode,
  hint,
  value,
  rows = 4,
  errors,
  onChange,
  onError,
}: {
  id: string;
  label: string;
  labelCode?: string;
  hint?: ReactNode;
  value: unknown;
  rows?: number;
  errors?: JsonFieldError[];
  onChange: (value: unknown) => void;
  onError?: (message: string | null) => void;
}) {
  const { t } = useI18n();
  const [text, setText] = useState(() =>
    value === undefined || value === null ? "" : JSON.stringify(value, null, 2),
  );
  const [error, setError] = useState<string | null>(null);

  const format = () => {
    if (text.trim().length === 0 || error) {
      return;
    }

    try {
      setText(JSON.stringify(JSON.parse(text), null, 2));
    } catch {
      // 当前文本已在 onChange 中标记为非法，这里不重复报错。
    }
  };

  const visible = (errors ?? []).slice(0, VISIBLE_ERRORS);
  const hidden = (errors ?? []).slice(VISIBLE_ERRORS);
  const describedBy = [
    hint ? `${id}-hint` : null,
    error ? `${id}-error` : null,
  ].filter(Boolean).join(" ") || undefined;

  return (
    <FieldFrame
      label={label}
      labelCode={labelCode}
      id={id}
      hint={hint}
      error={error}
      trailing={(
        <Button
          size="small"
          variant="quiet"
          onClick={format}
          disabled={text.trim().length === 0 || error !== null}
        >
          {t("gateway.plugins.formatJson")}
        </Button>
      )}
    >
      <Textarea
        id={id}
        className="f-control--code"
        rows={rows}
        value={text}
        spellCheck={false}
        placeholder="{ }"
        aria-describedby={describedBy}
        aria-invalid={error ? true : undefined}
        onChange={(event) => {
          const next = event.target.value;
          setText(next);

          if (next.trim().length === 0) {
            setError(null);
            onError?.(null);
            onChange(undefined);
            return;
          }

          try {
            const parsed = JSON.parse(next);
            setError(null);
            onError?.(null);
            onChange(parsed);
          } catch {
            const message = t("gateway.plugins.invalidJson");
            setError(message);
            onError?.(message);
          }
        }}
      />

      {visible.length > 0 ? (
        <ul className="f-plugin-error-list" aria-label={t("gateway.plugins.fieldErrors")}>
          {visible.map((item) => (
            <li key={`${item.field}-${item.message}`}>
              <code className="f-plugin-code">{item.field}</code>
              <span>{item.message}</span>
            </li>
          ))}
          {hidden.length > 0 ? (
            <li>
              <details>
                <summary>
                  {t("gateway.plugins.fieldErrorsMore", { count: hidden.length })}
                </summary>
                <ul>
                  {hidden.map((item) => (
                    <li key={`${item.field}-${item.message}`}>
                      <code className="f-plugin-code">{item.field}</code>
                      <span>{item.message}</span>
                    </li>
                  ))}
                </ul>
              </details>
            </li>
          ) : null}
        </ul>
      ) : null}
    </FieldFrame>
  );
}
