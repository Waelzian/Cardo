import { Plus } from "lucide-react";
import { Button } from "@/shared/components/ui/Button";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CONDITION_OPERATORS, emptyCondition, type ConditionRow } from "./routeFormModel";
import "../RoutesWorkspace.css";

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
    <div className="routes-rows" role="group" aria-label={ariaLabel}>
      {rows.map((row, index) => (
        <div className="routes-line routes-line--cond" key={index}>
          <Input
            aria-label={t("gateway.routes.form.conditionSubject")}
            value={row.subject}
            placeholder="header:x-api-version"
            onChange={(event) => update(index, { subject: event.target.value })}
          />
          <Select
            aria-label={t("gateway.routes.form.conditionOperator")}
            value={row.operator}
            onChange={(event) => update(index, { operator: event.target.value })}
          >
            {CONDITION_OPERATORS.map((operator) => (
              <option key={operator} value={operator}>
                {operator}
              </option>
            ))}
          </Select>
          <Input
            aria-label={t("gateway.routes.form.conditionValues")}
            value={row.values}
            placeholder="a, b"
            onChange={(event) => update(index, { values: event.target.value })}
          />
          <Button
            size="small"
            variant="quiet"
            aria-label={t("common.remove")}
            onClick={() => onChange(rows.filter((_, position) => position !== index))}
          >
            ×
          </Button>
        </div>
      ))}

      <Button
        size="small"
        variant="secondary"
        className="routes-line-add"
        onClick={() => onChange([...rows, emptyCondition()])}
      >
        <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
        {addLabel}
      </Button>
    </div>
  );
}
