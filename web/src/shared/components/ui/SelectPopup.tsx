import { Check } from "lucide-react";
import {
  Fragment,
  type CSSProperties,
  type Ref,
  type RefObject,
} from "react";
import { createPortal } from "react-dom";
import type { SelectOption } from "./selectOptions";
import "./FocusControls.css";

export function SelectPopup({
  popupRef,
  listId,
  ariaLabel,
  ariaLabelledby,
  style,
  options,
  currentValue,
  active,
  optionRefs,
  onActive,
  onChoose,
}: {
  popupRef: Ref<HTMLDivElement>;
  listId: string;
  ariaLabel?: string;
  ariaLabelledby?: string;
  style?: CSSProperties;
  options: SelectOption[];
  currentValue: string;
  active: number;
  optionRefs: RefObject<Array<HTMLDivElement | null>>;
  onActive: (index: number) => void;
  onChoose: (index: number) => void;
}) {
  return createPortal(
    <div
      ref={popupRef}
      id={listId}
      role="listbox"
      aria-label={ariaLabel}
      aria-labelledby={ariaLabelledby}
      className="f-select__popup"
      style={style}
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
            onMouseEnter={() => { if (!option.disabled) onActive(index); }}
            onClick={() => onChoose(index)}
          >
            <span className="f-select__option-label">{option.label}</span>
            {option.value === currentValue && <Check className="f-select__check" size={14} aria-hidden="true" />}
          </div>
        </Fragment>
      ))}
    </div>,
    document.body,
  );
}
