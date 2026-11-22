import { Plus } from "lucide-react";
import { useI18n } from "@/i18n/I18nProvider";
import { CONDITION_OPERATORS, emptyCondition, type ConditionRow } from "./routeFormModel";

export function ConditionRows({
  rows,
  onChange,
  ariaLabel,
  addLabel,
}: {
  rows: ConditionRow[];
  onChange: (rows: ConditionRow[]) => void;
  ariaLabel: string;
  addLabel: string;
}) {
  const { t } = useI18n();

  const update = (index: number, patch: Partial<ConditionRow>) => {
    onChange(rows.map((row, position) => (position === index ? { ...row, ...patch } : row)));
  };

  return (
    <div className="line-editor" role="group" aria-label={ariaLabel}>
      {rows.map((row, index) => (
        <div className="cond-line" key={index}>
          <div className="field">
            <input
              aria-label={t("gateway.routes.form.conditionSubject")}
              value={row.subject}
              placeholder="header:x-api-version"
              onChange={(event) => update(index, { subject: event.target.value })}
            />
          </div>
          <div className="field field-op">
            <select
              aria-label={t("gateway.routes.form.conditionOperator")}
              value={row.operator}
              onChange={(event) => update(index, { operator: event.target.value })}
            >
              {CONDITION_OPERATORS.map((operator) => (
                <option key={operator} value={operator}>
                  {operator}
                </option>
              ))}
            </select>
          </div>
          <div className="field">
            <input
              aria-label={t("gateway.routes.form.conditionValues")}
              value={row.values}
              placeholder="a, b"
              onChange={(event) => update(index, { values: event.target.value })}
            />
          </div>
          <button
            type="button"
            className="btn btn-small btn-quiet"
            aria-label={t("common.remove")}
            onClick={() => onChange(rows.filter((_, position) => position !== index))}
          >
            ×
          </button>
        </div>
      ))}

      <button type="button" className="btn btn-small" onClick={() => onChange([...rows, emptyCondition()])}>
        <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
        {addLabel}
      </button>
    </div>
  );
}
