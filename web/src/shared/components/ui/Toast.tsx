import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type CSSProperties,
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
  /** 退场中：脱离文档流，停在 top 位置淡出。 */
  leaving?: boolean;
  top?: number;
  paused?: boolean;
};

type ToastValue = {
  notify: (kind: ToastKind, message: string, action?: ToastAction) => void;
};

const ToastContext = createContext<ToastValue | null>(null);
const MAX_VISIBLE = 4;
const EXIT_MS = 120;

export function ToastProvider({ children }: { children: ReactNode }) {
  const { t } = useI18n();
  const [items, setItems] = useState<ToastItem[]>([]);
  const nextId = useRef(1);
  const timers = useRef(new Map<number, number>());
  const remaining = useRef(new Map<number, number>());
  const started = useRef(new Map<number, number>());
  const nodes = useRef(new Map<number, HTMLDivElement>());
  const anchored = useRef(new Map<number, number>());

  const drop = useCallback((id: number) => {
    window.clearTimeout(timers.current.get(id));
    timers.current.delete(id);
    remaining.current.delete(id);
    started.current.delete(id);
    anchored.current.delete(id);
    setItems((current) => current.filter((item) => item.id !== id));
  }, []);

  const dismiss = useCallback((id: number) => {
    window.clearTimeout(timers.current.get(id));
    timers.current.delete(id);
    remaining.current.delete(id);
    started.current.delete(id);

    const top = nodes.current.get(id)?.offsetTop ?? 0;
    // 记下其余提示的位置：它们补位时从旧位置滑到新位置，而不是跳动。
    for (const [other, node] of nodes.current) {
      if (other !== id) {
        anchored.current.set(other, node.getBoundingClientRect().top);
      }
    }

    setItems((current) => current.map((item) => (
      item.id === id ? { ...item, leaving: true, paused: false, top } : item
    )));
    window.setTimeout(() => drop(id), EXIT_MS);
  }, [drop]);

  const arm = useCallback((id: number, delay: number) => {
    started.current.set(id, Date.now());
    remaining.current.set(id, delay);
    timers.current.set(id, window.setTimeout(() => dismiss(id), delay));
  }, [dismiss]);

  const setPaused = useCallback((id: number, paused: boolean) => {
    setItems((current) => current.map((item) => (item.id === id ? { ...item, paused } : item)));
  }, []);

  const pause = useCallback((id: number) => {
    setPaused(id, true);
    const timer = timers.current.get(id);
    if (!timer) return;
    window.clearTimeout(timer);
    timers.current.delete(id);
    const left = (remaining.current.get(id) ?? 0) - (Date.now() - (started.current.get(id) ?? Date.now()));
    remaining.current.set(id, Math.max(left, 800));
  }, [setPaused]);

  const resume = useCallback((id: number) => {
    setPaused(id, false);
    if (timers.current.has(id)) return;
    arm(id, remaining.current.get(id) ?? 4000);
  }, [arm, setPaused]);

  // 布局变化后，按记录的旧位置让留存的提示滑到新位置。
  useLayoutEffect(() => {
    if (anchored.current.size === 0) return;

    for (const [id, top] of anchored.current) {
      const node = nodes.current.get(id);
      if (!node) continue;
      const delta = top - node.getBoundingClientRect().top;
      if (delta !== 0) {
        node.animate(
          [{ transform: `translateY(${delta}px)` }, { transform: "translateY(0)" }],
          { duration: 200, easing: "cubic-bezier(0.16, 1, 0.3, 1)" },
        );
      }
    }

    anchored.current.clear();
  }, [items]);

  useEffect(() => {
    const pending = timers.current;
    return () => {
      for (const timer of pending.values()) window.clearTimeout(timer);
    };
  }, []);

  const notify = useCallback(
    (kind: ToastKind, message: string, action?: ToastAction) => {
      const id = nextId.current++;
      const delay = action ? 6000 : 4000;
      const active = items.filter((item) => !item.leaving);

      // 超出上限时让最旧的提示走退场，其余顺势补位，而不是被直接截掉。
      for (const item of active.slice(0, Math.max(0, active.length - MAX_VISIBLE + 1))) {
        dismiss(item.id);
      }

      for (const [other, node] of nodes.current) {
        anchored.current.set(other, node.getBoundingClientRect().top);
      }

      setItems((current) => [...current, { id, kind, message, action, delay }]);
      arm(id, delay);
    },
    [arm, dismiss, items],
  );

  const value = useMemo<ToastValue>(() => ({ notify }), [notify]);

  return (
    <ToastContext.Provider value={value}>
      {children}
      <div className="toast-stack" aria-live="polite" aria-atomic="false">
        {items.map((item) => (
          <div
            key={item.id}
            ref={(node) => {
              if (node) nodes.current.set(item.id, node);
              else nodes.current.delete(item.id);
            }}
            className={`toast toast--${item.kind}`}
            data-leaving={item.leaving ? "" : undefined}
            data-paused={item.paused ? "" : undefined}
            style={item.leaving ? { position: "absolute", top: item.top, insetInline: 0 } : undefined}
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
            <button type="button" className="toast-close" onClick={() => dismiss(item.id)} aria-label={t("common.close")}>
              <X size={12} strokeWidth={1.5} aria-hidden="true" />
            </button>
            <i
              className="toast__timer"
              aria-hidden="true"
              style={{ "--toast-delay": `${item.delay}ms` } as CSSProperties}
            />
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
