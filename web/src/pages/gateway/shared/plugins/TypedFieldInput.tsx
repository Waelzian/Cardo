import { useState } from "react";
import type { PluginField } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

type Headers = Record<string, string>;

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

export function TypedFieldInput({
  plugin,
  field,
  value,
  onChange,
  onJsonError,
}: {
  plugin: string;
  field: PluginField;
  value: unknown;
  onChange: (value: unknown) => void;
  onJsonError?: (message: string | null) => void;
}) {
  const id = `plugin-${plugin}-${field.name}`.replaceAll(".", "-");
  const label = field.name;
  const hint = field.description ?? undefined;

  if (field.type === "json") {
    return (
      <JsonTextInput
        id={id}
        label={label}
        hint={hint}
        value={value}
        onChange={onChange}
        onError={onJsonError}
      />
    );
  }

  if (field.type === "boolean") {
    return (
      <label className="check">
        <input
          type="checkbox"
          checked={value === true}
          onChange={(event) => onChange(event.target.checked)}
        />
        <span>{label}</span>
      </label>
    );
  }

  if (field.type === "enum") {
    return (
      <Field label={label} htmlFor={id} hint={hint}>
        <div className="field">
          <select
            id={id}
            value={typeof value === "string" ? value : ""}
            onChange={(event) => onChange(event.target.value)}
          >
            <option value="">—</option>
            {(field.enumValues ?? []).map((option) => (
              <option key={option} value={option}>
                {option}
              </option>
            ))}
          </select>
        </div>
      </Field>
    );
  }

  if (field.type === "headers") {
    const headers = (value && typeof value === "object" ? value : {}) as Headers;
    const entries = Object.entries(headers);

    return (
      <Field label={label} htmlFor={id} hint={hint}>
        <div className="plugin-headers">
          {entries.map(([header, headerValue], index) => (
            <div className="plugin-headers-row" key={`${header}-${index}`}>
              <div className="field">
                <input
                  aria-label={`${label} header`}
                  value={header}
                  onChange={(event) => {
                    const next = { ...headers };
                    delete next[header];
                    next[event.target.value] = headerValue;
                    onChange(next);
                  }}
                />
              </div>
              <div className="field">
                <input
                  aria-label={`${label} value`}
                  value={headerValue}
                  onChange={(event) => onChange({ ...headers, [header]: event.target.value })}
                />
              </div>
              <button
                type="button"
                className="btn btn-small btn-quiet"
                onClick={() => {
                  const next = { ...headers };
                  delete next[header];
                  onChange(next);
                }}
              >
                ×
              </button>
            </div>
          ))}
          <button
            type="button"
            className="btn btn-small"
            onClick={() => onChange({ ...headers, "": "" })}
          >
            +
          </button>
        </div>
      </Field>
    );
  }

  if (field.type === "string_list" || field.type === "int_list") {
    const text = Array.isArray(value) ? value.join(", ") : "";
    return (
      <Field label={label} htmlFor={id} hint={hint}>
        <div className="field">
          <input
            id={id}
            value={text}
            placeholder="a, b, c"
            onChange={(event) =>
              onChange(
                event.target.value
                  .split(",")
                  .map((item) => item.trim())
                  .filter(Boolean)
                  .map((item) => (field.type === "int_list" ? Number(item) : item)),
              )
            }
          />
        </div>
      </Field>
    );
  }

  const numeric = field.type === "number" || field.type === "integer";
  const textValue = typeof value === "number" || typeof value === "string" ? String(value) : "";

  return (
    <Field label={label} htmlFor={id} hint={hint}>
      <div className="field">
        <input
          id={id}
          type={numeric ? "number" : "text"}
          step={field.type === "integer" ? 1 : "any"}
          min={field.min ?? undefined}
          max={field.max ?? undefined}
          value={textValue}
          onChange={(event) => {
            if (!numeric) {
              onChange(event.target.value);
              return;
            }

            onChange(event.target.value === "" ? "" : Number(event.target.value));
          }}
        />
      </div>
    </Field>
  );
}
