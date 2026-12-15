import { Children, isValidElement, type ReactNode } from "react";

export type SelectOption = {
  value: string;
  label: ReactNode;
  text: string;
  disabled: boolean;
  group: string | null;
};

function textOf(node: ReactNode): string {
  if (typeof node === "string" || typeof node === "number") {
    return String(node);
  }

  if (Array.isArray(node)) {
    return node.map(textOf).join("");
  }

  return "";
}

/** Reads `<option>` / `<optgroup>` children so the custom listbox keeps the native API. */
export function collectSelectOptions(children: ReactNode): SelectOption[] {
  const options: SelectOption[] = [];

  function visit(nodes: ReactNode, group: string | null) {
    Children.forEach(nodes, (child) => {
      if (!isValidElement(child)) {
        return;
      }

      if (child.type === "optgroup") {
        const props = child.props as { label?: ReactNode; children?: ReactNode };
        visit(props.children, textOf(props.label) || null);
        return;
      }

      if (child.type !== "option") {
        return;
      }

      const props = child.props as { value?: string | number; disabled?: boolean; children?: ReactNode };
      const label = props.children;

      options.push({
        value: props.value === undefined ? textOf(label) : String(props.value),
        label,
        text: textOf(label),
        disabled: Boolean(props.disabled),
        group,
      });
    });
  }

  visit(children, null);
  return options;
}
