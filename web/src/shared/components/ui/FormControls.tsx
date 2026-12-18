import { Eye, EyeOff } from "lucide-react";
import { cloneElement, useState } from "react";
import type { ComponentPropsWithRef, ReactElement, ReactNode } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Select } from "./SelectControl";
import "./FocusControls.css";

export { Select };
export type { SelectProps } from "./SelectControl";

type FieldElement = "input" | "select" | "textarea";
type ControlProps<T extends FieldElement> = ComponentPropsWithRef<T> & { invalid?: boolean };
type ChoiceProps = Omit<ControlProps<"input">, "type">;

function controlClass(base: string, className?: string) {
  return className ? `${base} ${className}` : base;
}

function PasswordInput({ invalid, className, "aria-invalid": ariaInvalid, ...props }: ControlProps<"input">) {
  const { t } = useI18n();
  const [visible, setVisible] = useState(false);

  return (
    <span className="f-password-wrap">
      <input
        {...props}
        type={visible ? "text" : "password"}
        className={controlClass("f-control", className)}
        aria-invalid={invalid || ariaInvalid}
      />
      {!props.disabled ? (
        <button
          type="button"
          className="f-password-toggle"
          aria-label={visible ? t("common.hidePassword") : t("common.showPassword")}
          aria-pressed={visible}
          onClick={() => setVisible((prev) => !prev)}
        >
          {visible ? <EyeOff size={15} aria-hidden="true" /> : <Eye size={15} aria-hidden="true" />}
        </button>
      ) : null}
    </span>
  );
}

export function Input({ invalid, className, "aria-invalid": ariaInvalid, ...props }: ControlProps<"input">) {
  if (props.type === "password") {
    return <PasswordInput {...props} invalid={invalid} className={className} aria-invalid={ariaInvalid} />;
  }

  const isNumber = props.type === "number";
  const handleWheel: ControlProps<"input">["onWheel"] = isNumber
    ? (event) => {
      if (document.activeElement === event.currentTarget) {
        event.currentTarget.blur();
      }
      props.onWheel?.(event);
    }
    : props.onWheel;

  return (
    <input
      {...props}
      inputMode={props.inputMode ?? (isNumber ? "decimal" : undefined)}
      onWheel={handleWheel}
      className={controlClass("f-control", className)}
      aria-invalid={invalid || ariaInvalid}
    />
  );
}

export function Textarea({ invalid, className, "aria-invalid": ariaInvalid, ...props }: ControlProps<"textarea">) {
  return <textarea {...props} className={controlClass("f-control f-control--multiline", className)} aria-invalid={invalid || ariaInvalid} />;
}

export function Checkbox({ invalid, className, "aria-invalid": ariaInvalid, ...props }: ChoiceProps) {
  return <input {...props} type="checkbox" className={controlClass("f-choice", className)} aria-invalid={invalid || ariaInvalid} />;
}

export function Radio({ invalid, className, "aria-invalid": ariaInvalid, ...props }: ChoiceProps) {
  return <input {...props} type="radio" className={controlClass("f-choice", className)} aria-invalid={invalid || ariaInvalid} />;
}

export function Switch({ invalid, className, "aria-invalid": ariaInvalid, ...props }: ChoiceProps) {
  return <input {...props} type="checkbox" role="switch" className={controlClass("f-choice f-choice--switch", className)} aria-invalid={invalid || ariaInvalid} />;
}

type FieldChildProps = Pick<ControlProps<"input">, "id" | "type" | "aria-describedby" | "aria-invalid" | "required">;

export type FormFieldProps = {
  id: string;
  label: ReactNode;
  hint?: ReactNode;
  error?: ReactNode;
  required?: boolean;
  className?: string;
  children: ReactElement<FieldChildProps>;
};

/** 必填用文字说明而不是星号；控件自身带 required，标记对读屏隐藏以免重复。 */
function RequiredMark({ label }: { label: string }) {
  return <span className="f-field__required" aria-hidden="true">{label}</span>;
}

/** Wrap one direct control. The field owns its id and preserves existing description references. */
export function FormField({ id, label, hint, error, required, className, children }: FormFieldProps) {
  const { t } = useI18n();
  const hintId = hint ? `${id}-hint` : undefined;
  const errorId = error ? `${id}-error` : undefined;
  const descriptionIds = new Set(children.props["aria-describedby"]?.match(/\S+/g));
  if (hintId) descriptionIds.add(hintId);
  if (errorId) descriptionIds.add(errorId);

  const isRequired = required ?? children.props.required;
  const control = cloneElement(children, {
    id,
    required: isRequired,
    "aria-describedby": [...descriptionIds].join(" ") || undefined,
    "aria-invalid": errorId ? true : children.props["aria-invalid"],
  });
  const isChoice = children.type === Checkbox || children.type === Radio || children.type === Switch
    || children.props.type === "checkbox" || children.props.type === "radio";
  const baseClass = `${isChoice ? "f-field f-field--choice" : "f-field"}${errorId ? " f-field--error" : ""}`;
  const fieldLabel = (
    <label className="f-field__label" htmlFor={id}>
      {label}{isRequired && <RequiredMark label={t("common.required")} />}
    </label>
  );

  return (
    <div className={controlClass(baseClass, className)}>
      {isChoice ? <>{control}{fieldLabel}</> : <>{fieldLabel}{control}</>}
      {hintId && <div className="f-field__hint" id={hintId}>{hint}</div>}
      {errorId && <div className="f-field__error" id={errorId} role="alert">{error}</div>}
    </div>
  );
}

/** A labelled set of checkboxes; children are `<label className="f-check-option">` rows. */
export function CheckboxGroup({ legend, hint, error, className, children }: {
  legend: ReactNode;
  hint?: ReactNode;
  error?: ReactNode;
  className?: string;
  children: ReactNode;
}) {
  return (
    <fieldset className={controlClass(error ? "f-check-field f-field--error" : "f-check-field", className)}>
      <legend className="f-field__label">{legend}</legend>
      {hint && <p className="f-field__hint">{hint}</p>}
      <div className="f-check-options">{children}</div>
      {error && <p className="f-field__error" role="alert">{error}</p>}
    </fieldset>
  );
}

/** Field shell for composite controls; the caller owns ids and description wiring. */
export function FieldFrame({
  id,
  htmlFor,
  label,
  labelCode,
  hint,
  error,
  required,
  trailing,
  className,
  children,
}: {
  id?: string;
  htmlFor?: string;
  label: ReactNode;
  labelCode?: string;
  hint?: ReactNode;
  error?: ReactNode;
  required?: boolean;
  trailing?: ReactNode;
  className?: string;
  children: ReactNode;
}) {
  const { t } = useI18n();
  const controlId = htmlFor ?? id;
  const hintId = hint && controlId ? `${controlId}-hint` : undefined;
  const errorId = error && controlId ? `${controlId}-error` : undefined;

  return (
    <div className={controlClass(error ? "f-field f-field--error" : "f-field", className)}>
      <div className="f-field__label-row">
        {controlId
          ? <label className="f-field__label" htmlFor={controlId}>{label}</label>
          : <span className="f-field__label">{label}</span>}
        {labelCode && <code className="f-field__code">{labelCode}</code>}
        {required && <RequiredMark label={t("common.required")} />}
        {trailing && <span className="f-field__trailing">{trailing}</span>}
      </div>
      {children}
      {hint && <div className="f-field__hint" id={hintId}>{hint}</div>}
      {error && <div className="f-field__error" id={errorId} role="alert">{error}</div>}
    </div>
  );
}
