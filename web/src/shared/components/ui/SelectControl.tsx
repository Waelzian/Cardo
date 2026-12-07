import { Check, ChevronDown } from "lucide-react";
import {
  Fragment,
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type CSSProperties,
  type KeyboardEvent,
  type ReactNode,
} from "react";
import { createPortal } from "react-dom";
import { useExitRef } from "@/shared/hooks/useExitRef";
import { collectSelectOptions } from "./selectOptions";
import { computePopupPosition, type PopupPosition } from "./selectPosition";
import "./FocusControls.css";

export type SelectChangeEvent = {
  target: { value: string };
  currentTarget: { value: string };
};

export type SelectProps = {
  id?: string;
  className?: string;
  title?: string;
  disabled?: boolean;
  required?: boolean;
  invalid?: boolean;
  value?: string | number;
  defaultValue?: string | number;
  onChange?: (event: SelectChangeEvent) => void;
  children?: ReactNode;
  "aria-label"?: string;
  "aria-labelledby"?: string;
  "aria-describedby"?: string;
  "aria-invalid"?: boolean | "true" | "false";
};

/**
 * Select-only combobox: a native-feeling select with a themed listbox.
 * The trigger keeps focus; options are announced through aria-activedescendant.
 */
export function Select({
  invalid,
  className,
  value,
  defaultValue,
  onChange,
  disabled,
  children,
  id,
  title,
  required: _required,
  "aria-label": ariaLabel,
  "aria-labelledby": ariaLabelledby,
  "aria-describedby": ariaDescribedby,
  "aria-invalid": ariaInvalid,
}: SelectProps) {
  const controlled = value !== undefined;
  const [innerValue, setInnerValue] = useState(() => defaultValue === undefined ? "" : String(defaultValue));
  const currentValue = String(controlled ? value ?? "" : innerValue);
  const options = useMemo(() => collectSelectOptions(children), [children]);
  const selected = options.find((option) => option.value === currentValue);
  const listId = useId();
  const triggerRef = useRef<HTMLButtonElement>(null);
  const optionRefs = useRef<Array<HTMLDivElement | null>>([]);
  const typeahead = useRef({ text: "", at: 0 });
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(-1);
  const [position, setPosition] = useState<PopupPosition | null>(null);
  // 关闭时浮层直接卸载，由退场残影补上淡出。
  const popupNode = useRef<HTMLDivElement>(null);
  const popupRef = useExitRef(popupNode);

  const firstEnabled = useCallback(
    () => options.findIndex((option) => !option.disabled),
    [options],
  );

  const lastEnabled = useCallback(() => {
    for (let index = options.length - 1; index >= 0; index -= 1) {
      if (!options[index].disabled) return index;
    }
    return -1;
  }, [options]);

  const place = useCallback(() => {
    const trigger = triggerRef.current;
    if (trigger) {
      setPosition(computePopupPosition(trigger));
    }
  }, []);

  const openList = useCallback((preferLast = false) => {
    if (disabled || options.length === 0) return;

    const selectedIndex = options.findIndex((option) => option.value === currentValue && !option.disabled);
    setActive(selectedIndex >= 0 ? selectedIndex : preferLast ? lastEnabled() : firstEnabled());
    place();
    setOpen(true);
  }, [currentValue, disabled, firstEnabled, lastEnabled, options, place]);

  function closeList() {
    setOpen(false);
    setActive(-1);
  }

  function choose(index: number) {
    const option = options[index];
    if (!option || option.disabled) return;

    if (!controlled) {
      setInnerValue(option.value);
    }

    closeList();
    triggerRef.current?.focus({ preventScroll: true });

    if (option.value !== currentValue) {
      onChange?.({ target: { value: option.value }, currentTarget: { value: option.value } });
    }
  }

  function moveActive(delta: 1 | -1) {
    if (options.length === 0) return;

    let index = active;
    for (let step = 0; step < options.length; step += 1) {
      index = (index + delta + options.length) % options.length;
      if (!options[index].disabled) {
        setActive(index);
        return;
      }
    }
  }

  function typeAhead(character: string) {
    const now = Date.now();
    const text = now - typeahead.current.at > 700 ? character : typeahead.current.text + character;
    typeahead.current = { text: text.toLowerCase(), at: now };

    const start = active >= 0 ? active : 0;
    for (let step = 1; step <= options.length; step += 1) {
      const index = (start + step) % options.length;
      const option = options[index];
      if (!option.disabled && option.text.toLowerCase().startsWith(typeahead.current.text)) {
        setActive(index);
        return;
      }
    }
  }

  function onTriggerKeyDown(event: KeyboardEvent<HTMLButtonElement>) {
    if (disabled || event.nativeEvent.isComposing) return;

    switch (event.key) {
      case "ArrowDown":
        event.preventDefault();
        if (open) moveActive(1);
        else openList();
        break;
      case "ArrowUp":
        event.preventDefault();
        if (open) moveActive(-1);
        else openList(true);
        break;
      case "Enter":
      case " ":
        event.preventDefault();
        if (!open) openList();
        else if (active >= 0) choose(active);
        break;
      case "Escape":
        if (open) {
          event.preventDefault();
          closeList();
        }
        break;
      case "Tab":
        if (open) closeList();
        break;
      case "Home":
        if (open) {
          event.preventDefault();
          setActive(firstEnabled());
        }
        break;
      case "End":
        if (open) {
          event.preventDefault();
          setActive(lastEnabled());
        }
        break;
      default:
        if (!event.ctrlKey && !event.metaKey && !event.altKey && event.key.length === 1) {
          event.preventDefault();
          if (!open) openList();
          typeAhead(event.key);
        }
    }
  }

  useLayoutEffect(() => {
    if (open) place();
  }, [open, place]);

  useLayoutEffect(() => {
    if (!open || active < 0) return;
    optionRefs.current[active]?.scrollIntoView({ block: "nearest" });
  }, [open, active]);

  useEffect(() => {
    if (!open) return;

    const onPointerDown = (event: PointerEvent) => {
      const target = event.target as Node;
      if (triggerRef.current?.contains(target) || popupNode.current?.contains(target)) return;
      setOpen(false);
      setActive(-1);
    };
    const onViewportChange = (event: Event) => {
      if (event.target instanceof Node && popupNode.current?.contains(event.target)) return;
      place();
    };

    document.addEventListener("pointerdown", onPointerDown, true);
    window.addEventListener("resize", onViewportChange);
    window.addEventListener("scroll", onViewportChange, true);
    return () => {
      document.removeEventListener("pointerdown", onPointerDown, true);
      window.removeEventListener("resize", onViewportChange);
      window.removeEventListener("scroll", onViewportChange, true);
    };
  }, [open, place]);

  const popupStyle = position
    ? {
        left: position.left,
        width: position.width,
        maxHeight: position.maxHeight,
        top: position.top,
        bottom: position.bottom,
        // 入场方向跟随翻开方向：向下则从上方收拢，向上则从下方收拢。
        "--f-select-origin": position.below ? "top" : "bottom",
        "--f-select-shift": position.below ? "-3px" : "3px",
      } as CSSProperties
    : undefined;

  return (
    <>
      <button
        ref={triggerRef}
        id={id}
        type="button"
        role="combobox"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={open ? listId : undefined}
        aria-owns={open ? listId : undefined}
        aria-activedescendant={open && active >= 0 ? `${listId}-${active}` : undefined}
        aria-autocomplete="none"
        aria-label={ariaLabel}
        aria-labelledby={ariaLabelledby}
        aria-describedby={ariaDescribedby}
        aria-invalid={invalid || ariaInvalid}
        className={["f-control", "f-select__trigger", className].filter(Boolean).join(" ")}
        disabled={disabled}
        title={title}
        onClick={() => {
          if (open) closeList();
          else openList();
        }}
        onKeyDown={onTriggerKeyDown}
      >
        <span className="f-select__value">{selected?.label ?? "—"}</span>
        <ChevronDown className="f-select__chevron" size={16} strokeWidth={1.6} aria-hidden="true" />
      </button>

      {open && position && createPortal(
        <div
          ref={popupRef}
          id={listId}
          role="listbox"
          aria-label={ariaLabel}
          aria-labelledby={ariaLabelledby}
          className="f-select__popup"
          style={popupStyle}
          onMouseDown={(event) => event.preventDefault()}
        >
          {options.map((option, index) => (
            <Fragment key={`${option.group ?? ""}:${option.value}:${index}`}>
              {option.group && option.group !== options[index - 1]?.group && (
                <div className="f-select__group" role="presentation">{option.group}</div>
              )}
              <div
                id={`${listId}-${index}`}
                ref={(node) => { optionRefs.current[index] = node; }}
                role="option"
                aria-selected={option.value === currentValue}
                aria-disabled={option.disabled || undefined}
                data-active={index === active || undefined}
                className={`f-select__option${option.value === currentValue ? " is-selected" : ""}`}
                onMouseEnter={() => { if (!option.disabled) setActive(index); }}
                onClick={() => choose(index)}
              >
                <span className="f-select__option-label">{option.label}</span>
                {option.value === currentValue && <Check className="f-select__check" size={14} aria-hidden="true" />}
              </div>
            </Fragment>
          ))}
        </div>,
        document.body,
      )}
    </>
  );
}
