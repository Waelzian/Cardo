import { Plus, Trash2 } from "lucide-react";
import type { ReactNode } from "react";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { rowId, type EnvRow, type PortRow, type VolumeRow } from "./quickManifest";

function QuickRows({ title, hint, addLabel, onAdd, children }: {
  title: string;
  hint: string;
  addLabel: string;
  onAdd: () => void;
  children: ReactNode;
}) {
  return (
    <fieldset className="apps-quick-fieldset">
      <legend>{title}</legend>
      <p className="f-field__hint">{hint}</p>
      <div className="apps-quick-rows">{children}</div>
      <Button size="small" variant="quiet" onClick={onAdd}>
        <Plus size={14} aria-hidden="true" /> {addLabel}
      </Button>
    </fieldset>
  );
}

function RemoveRow({ label, onClick, disabled }: { label: string; onClick: () => void; disabled?: boolean }) {
  return (
    <button
      type="button"
      className="apps-remove-row"
      title={label}
      aria-label={label}
      onClick={onClick}
      disabled={disabled}
    >
      <Trash2 size={14} aria-hidden="true" />
    </button>
  );
}

export function PortRows({ rows, onChange }: { rows: PortRow[]; onChange: (rows: PortRow[]) => void }) {
  const { t } = useI18n();

  function patch(id: string, value: Partial<PortRow>) {
    onChange(rows.map((row) => row.id === id ? { ...row, ...value } : row));
  }

  return (
    <QuickRows
      title={t("apps.quick.ports")}
      hint={t("apps.quick.portsHint")}
      addLabel={t("apps.quick.addPort")}
      onAdd={() => onChange([...rows, { id: rowId(), containerPort: "", hostPort: "", protocol: "tcp" }])}
    >
      {rows.map((row, index) => (
        <div className="apps-row apps-row--ports" key={row.id}>
          <Input
            className="mono"
            inputMode="numeric"
            aria-label={t("apps.quick.containerPort")}
            placeholder={t("apps.quick.containerPort")}
            value={row.containerPort}
            onChange={(event) => patch(row.id, { containerPort: event.target.value })}
          />
          <Input
            className="mono"
            inputMode="numeric"
            aria-label={t("apps.quick.hostPort")}
            placeholder={t("apps.quick.hostPort")}
            value={row.hostPort}
            onChange={(event) => patch(row.id, { hostPort: event.target.value })}
          />
          <Select
            aria-label={t("apps.quick.protocol")}
            value={row.protocol}
            onChange={(event) => patch(row.id, { protocol: event.target.value as "tcp" | "udp" })}
          >
            <option value="tcp">tcp</option>
            <option value="udp">udp</option>
          </Select>
          <RemoveRow
            label={t("apps.quick.removePort")}
            onClick={() => onChange(rows.filter((item) => item.id !== row.id))}
            disabled={rows.length === 1 && index === 0}
          />
        </div>
      ))}
    </QuickRows>
  );
}

export function EnvRows({ rows, onChange }: { rows: EnvRow[]; onChange: (rows: EnvRow[]) => void }) {
  const { t } = useI18n();

  return (
    <QuickRows
      title={t("apps.quick.env")}
      hint={t("apps.quick.envHint")}
      addLabel={t("apps.quick.addEnv")}
      onAdd={() => onChange([...rows, { id: rowId(), name: "", value: "" }])}
    >
      {rows.map((row) => (
        <div className="apps-row apps-row--env" key={row.id}>
          <Input
            className="mono"
            aria-label={t("apps.quick.envName")}
            placeholder="DATABASE_URL"
            value={row.name}
            onChange={(event) => onChange(rows.map((item) => item.id === row.id ? { ...item, name: event.target.value } : item))}
          />
          <Input
            className="mono"
            aria-label={t("apps.quick.envValue")}
            placeholder={t("apps.quick.envValue")}
            value={row.value}
            onChange={(event) => onChange(rows.map((item) => item.id === row.id ? { ...item, value: event.target.value } : item))}
          />
          <RemoveRow
            label={t("apps.quick.removeEnv")}
            onClick={() => onChange(rows.filter((item) => item.id !== row.id))}
          />
        </div>
      ))}
    </QuickRows>
  );
}

export function VolumeRows({ rows, onChange }: { rows: VolumeRow[]; onChange: (rows: VolumeRow[]) => void }) {
  const { t } = useI18n();

  return (
    <QuickRows
      title={t("apps.quick.volumes")}
      hint={t("apps.quick.volumesHint")}
      addLabel={t("apps.quick.addVolume")}
      onAdd={() => onChange([...rows, { id: rowId(), containerPath: "", readOnly: false }])}
    >
      {rows.map((row) => (
        <div className="apps-row apps-row--volumes" key={row.id}>
          <Input
            className="mono"
            aria-label={t("apps.quick.containerPath")}
            placeholder="/data"
            value={row.containerPath}
            onChange={(event) => onChange(rows.map((item) => item.id === row.id ? { ...item, containerPath: event.target.value } : item))}
          />
          <label className="f-check-option">
            <Checkbox
              checked={row.readOnly}
              onChange={(event) => onChange(rows.map((item) => item.id === row.id ? { ...item, readOnly: event.target.checked } : item))}
            />
            <span>{t("apps.quick.readOnly")}</span>
          </label>
          <RemoveRow
            label={t("apps.quick.removeVolume")}
            onClick={() => onChange(rows.filter((item) => item.id !== row.id))}
          />
        </div>
      ))}
    </QuickRows>
  );
}
