import {
  createContext,
  useCallback,
  useContext,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { Check, Info, X } from "lucide-react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./Toast.css";

type ToastKind = "success" | "error" | "info";

type ToastAction = { label: string; onClick: () => void };

type ToastItem = {
  id: number;
  kind: ToastKind;
  message: string;
  action?: ToastAction;
  delay: number;
};

type ToastValue = {
  notify: (kind: ToastKind, message: string, action?: ToastAction) => void;
};

const ToastContext = createContext<ToastValue | null>(null);

export function ToastProvider({ children }: { children: ReactNode }) {
  const { t } = useI18n();
  const [items, setItems] = useState<ToastItem[]>([]);
  const nextId = useRef(1);
  const timers = useRef(new Map<number, number>());
  const remaining = useRef(new Map<number, number>());
  const started = useRef(new Map<number, number>());

  const dismiss = useCallback((id: number) => {
    const timer = timers.current.get(id);
    if (timer) window.clearTimeout(timer);
    timers.current.delete(id);
    remaining.current.delete(id);
    started.current.delete(id);
    setItems((current) => current.filter((item) => item.id !== id));
  }, []);

  const arm = useCallback((id: number, delay: number) => {
    started.current.set(id, Date.now());
    remaining.current.set(id, delay);
    timers.current.set(id, window.setTimeout(() => dismiss(id), delay));
  }, [dismiss]);

  const pause = useCallback((id: number) => {
    const timer = timers.current.get(id);
    if (!timer) return;
    window.clearTimeout(timer);
    timers.current.delete(id);
    const left = (remaining.current.get(id) ?? 0) - (Date.now() - (started.current.get(id) ?? Date.now()));
    remaining.current.set(id, Math.max(left, 800));
  }, []);

  const resume = useCallback((id: number) => {
    if (timers.current.has(id)) return;
    arm(id, remaining.current.get(id) ?? 4000);
  }, [arm]);

  const notify = useCallback(
    (kind: ToastKind, message: string, action?: ToastAction) => {
      const id = nextId.current++;
      const delay = action ? 6000 : 4000;
      setItems((current) => [...current.slice(-3), { id, kind, message, action, delay }]);
      arm(id, delay);
    },
    [arm],
  );

  const value = useMemo<ToastValue>(() => ({ notify }), [notify]);

  return (
    <ToastContext.Provider value={value}>
      {children}
      <div className="toast-stack" aria-live="polite" aria-atomic="false">
        {items.map((item) => (
          <div
            key={item.id}
            className={`toast toast--${item.kind}`}
            role="status"
            onMouseEnter={() => pause(item.id)}
            onMouseLeave={() => resume(item.id)}
            onFocusCapture={() => pause(item.id)}
            onBlurCapture={() => resume(item.id)}
          >
            <i className="toast-mark" aria-hidden="true">
              {item.kind === "success" ? (
                <Check size={11} strokeWidth={2} />
              ) : item.kind === "error" ? (
                <X size={11} strokeWidth={2} />
              ) : (
                <Info size={11} strokeWidth={2} />
              )}
            </i>
            <span>{item.message}</span>
            {item.action ? (
              <button
                type="button"
                className="toast-action"
                onClick={() => {
                  item.action?.onClick();
                  dismiss(item.id);
                }}
              >
                {item.action.label}
              </button>
            ) : null}
            <button type="button" onClick={() => dismiss(item.id)} aria-label={t("common.close")}>
              <X size={12} strokeWidth={1.5} aria-hidden="true" />
            </button>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
}

export function useToast(): ToastValue {
  const value = useContext(ToastContext);
  if (!value) {
    throw new Error("useToast must be used inside ToastProvider");
  }

  return value;
}
