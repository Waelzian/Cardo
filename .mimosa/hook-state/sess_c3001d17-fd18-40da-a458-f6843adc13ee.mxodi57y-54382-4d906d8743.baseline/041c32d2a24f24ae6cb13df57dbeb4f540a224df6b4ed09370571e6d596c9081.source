import type { ReactNode } from "react";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";

/** 自由部署表单的紧凑字段集合；所有控件受控于同一个 state。 */
export function Text({
  id, label, value, onChange, placeholder, hint, required, mono, type,
}: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  hint?: string;
  required?: boolean;
  mono?: boolean;
  type?: string;
}) {
  return (
    <FormField id={id} label={label} hint={hint} required={required}>
      <Input id={id} type={type} value={value} placeholder={placeholder}
        className={mono ? "mono" : undefined}
        onChange={(event) => onChange(event.target.value)} />
    </FormField>
  );
}

export function Area({
  id, label, value, onChange, rows = 3, placeholder, hint, mono = true,
}: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  rows?: number;
  placeholder?: string;
  hint?: string;
  mono?: boolean;
}) {
  return (
    <FormField id={id} label={label} hint={hint}>
      <textarea id={id} className={`f-input${mono ? " mono" : ""}`} rows={rows}
        placeholder={placeholder} value={value}
        onChange={(event) => onChange(event.target.value)} />
    </FormField>
  );
}

export function Toggle({ id, label, checked, onChange, hint }: {
  id: string;
  label: string;
  checked: boolean;
  onChange: (value: boolean) => void;
  hint?: string;
}) {
  return (
    <FormField id={id} label={label} hint={hint}>
      <label className="freeform-toggle">
        <input id={id} type="checkbox" checked={checked}
          onChange={(event) => onChange(event.target.checked)} />
        <span>{checked ? "✓" : "—"}</span>
      </label>
    </FormField>
  );
}

export function SelectField({ id, label, value, onChange, children, hint }: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  children: ReactNode;
  hint?: string;
}) {
  return (
    <FormField id={id} label={label} hint={hint}>
      <Select id={id} value={value} onChange={(event) => onChange(event.target.value)}>
        {children}
      </Select>
    </FormField>
  );
}

export function Section({ title, description, children }: {
  title: string;
  description?: string;
  children: ReactNode;
}) {
  return (
    <section className="freeform-section">
      <header>
        <h3>{title}</h3>
        {description ? <p className="f-field__hint">{description}</p> : null}
      </header>
      <div className="freeform-grid">{children}</div>
    </section>
  );
}
