import type { ReactNode } from "react";

type Props = {
  label: string;
  /** 技术名（字段名），有译名时以小号等宽字跟在标签后。 */
  labelCode?: string;
  htmlFor?: string;
  error?: string | null;
  hint?: ReactNode;
  children: ReactNode;
  className?: string;
  trailing?: ReactNode;
};

export function Field({
  label,
  labelCode,
  htmlFor,
  error,
  hint,
  children,
  className,
  trailing,
}: Props) {
  const text = (
    <>
      {label}
      {labelCode ? <code className="plugin-field-code">{labelCode}</code> : null}
    </>
  );

  return (
    <div className={`field-group${className ? ` ${className}` : ""}`}>
      {trailing ? (
        <div className="field-label-row">
          <label htmlFor={htmlFor}>{text}</label>
          {trailing}
        </div>
      ) : (
        <label htmlFor={htmlFor}>{text}</label>
      )}
      {children}
      {error ? <span className="field-error">{error}</span> : null}
      {!error && hint ? <span className="muted field-hint">{hint}</span> : null}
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
