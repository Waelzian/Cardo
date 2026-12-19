import type { ComponentPropsWithRef } from "react";
import { LoaderCircle } from "lucide-react";
import "./FocusControls.css";

export type ButtonProps = Omit<ComponentPropsWithRef<"button">, "size"> & {
  variant?: "primary" | "secondary" | "quiet" | "danger" | "danger-solid" | "add";
  size?: "default" | "small";
  busy?: boolean;
};

export function Button({
  variant = "primary",
  size = "default",
  type = "button",
  busy = false,
  className,
  children,
  onClick,
  "aria-busy": ariaBusy,
  "aria-disabled": ariaDisabled,
  ...props
}: ButtonProps) {
  const blocksActivation = busy || ariaDisabled === true || ariaDisabled === "true";

  return (
    <button
      {...props}
      type={type}
      className={["f-button", `f-button--${variant}`, size === "small" && "f-button--small", className]
        .filter(Boolean).join(" ")}
      aria-busy={busy || ariaBusy}
      aria-disabled={busy || ariaDisabled}
      onClick={blocksActivation ? (event) => {
        event.preventDefault();
        event.stopPropagation();
      } : onClick}
    >
      {busy && <LoaderCircle className="f-button__spinner" size={16} aria-hidden="true" />}
      {children}
    </button>
  );
}
