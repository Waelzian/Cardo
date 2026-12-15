import { ChevronDown } from "lucide-react";
import { SelectPopup } from "./SelectPopup";
import type { SelectProps } from "./selectTypes";
import { useSelectBehavior } from "./useSelectBehavior";
import "./FocusControls.css";

export type { SelectChangeEvent, SelectProps } from "./selectTypes";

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
  const {
    currentValue,
    options,
    selected,
    listId,
    triggerRef,
    optionRefs,
    popupRef,
    open,
    active,
    setActive,
    position,
    popupStyle,
    openList,
    closeList,
    choose,
    onTriggerKeyDown,
  } = useSelectBehavior({ children, value, defaultValue, onChange, disabled });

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

      {open && position && (
        <SelectPopup
          popupRef={popupRef}
          listId={listId}
          ariaLabel={ariaLabel}
          ariaLabelledby={ariaLabelledby}
          style={popupStyle}
          options={options}
          currentValue={currentValue}
          active={active}
          optionRefs={optionRefs}
          onActive={setActive}
          onChoose={choose}
        />
      )}
    </>
  );
}
