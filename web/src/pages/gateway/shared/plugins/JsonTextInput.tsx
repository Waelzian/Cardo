import { useState } from "react";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import type { ReactNode } from "react";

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

  return (
    <Field
      label={label}
      labelCode={labelCode}
      htmlFor={id}
      hint={hint}
      error={error}
      trailing={
        <button
          type="button"
          className="btn btn-ghost btn-small"
          onClick={format}
          disabled={text.trim().length === 0 || error !== null}
        >
          {t("gateway.plugins.formatJson")}
        </button>
      }
    >
      <div className="field field-area">
        <textarea
          id={id}
          rows={rows}
          value={text}
          spellCheck={false}
          placeholder="{ }"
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
      </div>

      {visible.length > 0 ? (
        <ul className="plugin-error-list" aria-label={t("gateway.plugins.fieldErrors")}>
          {visible.map((item) => (
            <li key={`${item.field}-${item.message}`}>
              <code className="plugin-code">{item.field}</code>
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
                      <code className="plugin-code">{item.field}</code>
                      <span>{item.message}</span>
                    </li>
                  ))}
                </ul>
              </details>
            </li>
          ) : null}
        </ul>
      ) : null}
    </Field>
  );
}
