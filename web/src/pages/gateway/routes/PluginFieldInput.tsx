import type { PluginField } from "@/api/types";
import { Field } from "@/components/layout/Field";

type Headers = Record<string, string>;

export function PluginFieldInput({
  plugin,
  field,
  value,
  onChange,
}: {
  plugin: string;
  field: PluginField;
  value: unknown;
  onChange: (value: unknown) => void;
}) {
  const id = `plugin-${plugin}-${field.name}`.replaceAll(".", "-");
  const label = field.name;
  const hint = field.description ?? undefined;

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

export function pluginDefaults(fields: PluginField[]): Record<string, unknown> {
  const value: Record<string, unknown> = {};

  for (const field of fields) {
    if (field.default === null || field.default === undefined) {
      continue;
    }

    if (field.type === "headers") {
      value[field.name] = {};
    } else {
      value[field.name] = field.default;
    }
  }

  return value;
}

export function cleanPlugin(plugin: Record<string, unknown>): Record<string, unknown> {
  const result: Record<string, unknown> = {};

  for (const [key, value] of Object.entries(plugin)) {
    if (value === "" || value === null || value === undefined) {
      continue;
    }

    if (Array.isArray(value) && value.length === 0) {
      continue;
    }

    if (key.endsWith(".headers") || key === "headers.set" || key === "headers.add") {
      const headers = Object.fromEntries(
        Object.entries(value as Record<string, string>).filter(([name]) => name.trim()),
      );

      if (Object.keys(headers).length === 0) {
        continue;
      }

      result[key] = headers;
      continue;
    }

    result[key] = value;
  }

  return result;
}
