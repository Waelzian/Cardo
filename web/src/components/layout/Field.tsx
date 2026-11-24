import type { ReactNode } from "react";

type Props = {
  label: string;
  htmlFor?: string;
  error?: string | null;
  hint?: string;
  children: ReactNode;
  className?: string;
  trailing?: ReactNode;
};

export function Field({ label, htmlFor, error, hint, children, className, trailing }: Props) {
  return (
    <div className={`field-group${className ? ` ${className}` : ""}`}>
      {trailing ? (
        <div className="field-label-row">
          <label htmlFor={htmlFor}>{label}</label>
          {trailing}
        </div>
      ) : (
        <label htmlFor={htmlFor}>{label}</label>
      )}
      {children}
      {error ? <span className="field-error">{error}</span> : null}
      {!error && hint ? <span className="muted" style={{ fontSize: 10.5 }}>{hint}</span> : null}
    </div>
  );
}

export function LoadingBlock({ label }: { label: string }) {
  return (
    <div className="loading-block" role="status">
      <span className="spinner" aria-hidden="true" />
      {label}
    </div>
  );
}
