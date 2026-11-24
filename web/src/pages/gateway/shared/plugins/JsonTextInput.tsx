import { useState } from "react";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

/**
 * Free-form JSON field. The text stays local so typing does not reformat the
 * value on every keystroke; invalid JSON is reported upward and blocks saving.
 */
export function JsonTextInput({
  id,
  label,
  hint,
  value,
  rows = 4,
  onChange,
  onError,
}: {
  id: string;
  label: string;
  hint?: string;
  value: unknown;
  rows?: number;
  onChange: (value: unknown) => void;
  onError?: (message: string | null) => void;
}) {
  const { t } = useI18n();
  const [text, setText] = useState(() =>
    value === undefined || value === null ? "" : JSON.stringify(value, null, 2),
  );
  const [error, setError] = useState<string | null>(null);

  return (
    <Field label={label} htmlFor={id} hint={hint} error={error}>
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
    </Field>
  );
}
