import { X } from "lucide-react";
import { useEffect, useId, useRef, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { useExitRef } from "@/shared/hooks/useExitRef";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { currentRestoreTarget, focusableWithin, restoreFocus } from "./modalFocus";
import "./Modal.css";

type Props = {
  title: string;
  description?: string;
  children: ReactNode;
  footer?: ReactNode;
  wide?: boolean;
  /** 1040px，用于带章节导航或双栏工作台的表单。 */
  xl?: boolean;
  /** 固定高度的表单框架，切换章节时尺寸不跳动。 */
  tall?: boolean;
  bodyClassName?: string;
  onClose: () => void;
};

// Modals can stack (a step-up dialog opens above a form dialog). Only the
// topmost instance owns Escape and the Tab loop, so keys never leak through.
const modalStack: symbol[] = [];

export function Modal({
  title,
  description,
  children,
  footer,
  wide,
  xl,
  tall,
  bodyClassName,
  onClose,
}: Props) {
  const { t } = useI18n();
  const titleId = useId();
  const descriptionId = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  // 关闭时组件直接卸载，由遮罩的退场残影补上淡出。
  const backdropRef = useRef<HTMLDivElement>(null);
  const backdropExit = useExitRef(backdropRef);
  const instanceRef = useRef(Symbol("modal"));
  const onCloseRef = useRef(onClose);
  const restoreTargetRef = useRef<HTMLElement | null>(currentRestoreTarget());

  useEffect(() => {
    onCloseRef.current = onClose;
  }, [onClose]);

  useEffect(() => {
    const instance = instanceRef.current;
    const restoreTarget = restoreTargetRef.current;

    modalStack.push(instance);

    // Focus synchronously after the portal commits; requestAnimationFrame is
    // paused in background tabs, which would leave focus on <body>.
    const dialog = dialogRef.current;

    if (dialog
        && !(document.activeElement instanceof Node && dialog.contains(document.activeElement))) {
      const body = dialog.querySelector<HTMLElement>(".f-modal-body") ?? dialog;
      const target =
        dialog.querySelector<HTMLElement>("[data-autofocus]") ??
        focusableWithin(body)[0] ??
        focusableWithin(dialog)[0] ??
        dialog;

      target.focus({ preventScroll: true });
    }

    function onKeyDown(event: KeyboardEvent) {
      if (modalStack[modalStack.length - 1] !== instance) {
        return;
      }

      if (event.key === "Escape") {
        event.stopPropagation();
        onCloseRef.current();
        return;
      }

      if ((event.ctrlKey || event.metaKey) && event.key === "Enter") {
        // 仅触发常规 primary 提交，避免误触危险删除确认按钮（danger-solid）。
        const dialog = dialogRef.current;
        const submitBtn = dialog?.querySelector<HTMLButtonElement>(
          '.f-modal-foot .f-button--primary:not(:disabled):not([aria-disabled="true"]):not([aria-busy="true"])',
        );
        if (submitBtn) {
          event.preventDefault();
          submitBtn.click();
        }
        return;
      }

      if (event.key !== "Tab") {
        return;
      }

      const dialog = dialogRef.current;
      if (!dialog) {
        return;
      }

      const items = focusableWithin(dialog);
      if (items.length === 0) {
        event.preventDefault();
        dialog.focus({ preventScroll: true });
        return;
      }

      const first = items[0];
      const last = items[items.length - 1];
      const active = document.activeElement;

      if (!(active instanceof Node) || !dialog.contains(active)) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus({ preventScroll: true });
        return;
      }

      if (event.shiftKey && active === first) {
        event.preventDefault();
        last.focus({ preventScroll: true });
      } else if (!event.shiftKey && active === last) {
        event.preventDefault();
        first.focus({ preventScroll: true });
      }
    }

    // Capture phase: runs before page-level shortcuts while the dialog is open.
    document.addEventListener("keydown", onKeyDown, true);

    return () => {
      document.removeEventListener("keydown", onKeyDown, true);

      const index = modalStack.lastIndexOf(instance);
      if (index >= 0) {
        modalStack.splice(index, 1);
      }

      if (restoreTarget?.isConnected) {
        restoreFocus(restoreTarget);
      }
    };
  }, []);

  return createPortal(
    <div
      ref={backdropExit}
      className="f-modal-backdrop"
      role="presentation"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) {
          onClose();
        }
      }}
    >
      <div
        ref={dialogRef}
        className={`f-modal${wide ? " f-modal--wide" : ""}${xl ? " f-modal--xl" : ""}${tall ? " f-modal--tall" : ""}`}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={description ? descriptionId : undefined}
        tabIndex={-1}
      >
        <header className="f-modal-head">
          <div>
            <h2 id={titleId}>{title}</h2>
            {description ? <p id={descriptionId}>{description}</p> : null}
          </div>
          <button
            type="button"
            className="f-modal-close"
            onClick={onClose}
            aria-label={t("common.close")}
          >
            <X size={14} strokeWidth={1.5} aria-hidden="true" />
          </button>
        </header>
        <div className={`f-modal-body${bodyClassName ? ` ${bodyClassName}` : ""}`}>{children}</div>
        {footer ? <footer className="f-modal-foot">{footer}</footer> : null}
      </div>
    </div>,
    document.body,
  );
}
