import type { ReactNode } from "react";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

type Headers = Record<string, string>;

/** 请求头映射编辑器：一行一个键值对，可增删。 */
export function PluginHeadersInput({
  id,
  label,
  labelCode,
  hint,
  value,
  onChange,
  error,
}: {
  id: string;
  label: string;
  labelCode?: string;
  hint?: ReactNode;
  value: unknown;
  onChange: (value: unknown) => void;
  error?: string | null;
}) {
  const { t } = useI18n();
  const headers = (value && typeof value === "object" ? value : {}) as Headers;
  const entries = Object.entries(headers);

  return (
    <Field
      label={label}
      labelCode={labelCode}
      htmlFor={id}
      hint={hint}
      className="plugin-field--full"
      error={error}
    >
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
              aria-label={t("gateway.plugins.removeItem")}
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
          {t("gateway.plugins.addItem")}
        </button>
      </div>
    </Field>
  );
}
