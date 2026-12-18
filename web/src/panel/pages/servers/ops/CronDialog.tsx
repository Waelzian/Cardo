import { useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { SaveServerCronPayload, ServerCronEntry } from "@/shared/api/types";

/** 常用表达式快捷项；选择后仍可直接编辑。 */
const PRESETS = [
  { schedule: "*/5 * * * *", key: "servers.cron.preset.5m" },
  { schedule: "0 * * * *", key: "servers.cron.preset.hourly" },
  { schedule: "0 3 * * *", key: "servers.cron.preset.daily3" },
  { schedule: "0 3 * * 0", key: "servers.cron.preset.weekly" },
  { schedule: "0 3 1 * *", key: "servers.cron.preset.monthly" },
] as const;

export function CronDialog({ entry, busy, onSubmit, onClose }: {
  entry: ServerCronEntry | null;
  busy: boolean;
  onSubmit: (payload: SaveServerCronPayload) => void;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const [name, setName] = useState(entry?.name ?? "");
  const [schedule, setSchedule] = useState(entry?.schedule ?? "0 3 * * *");
  const [command, setCommand] = useState(entry?.command ?? "");
  const [enabled, setEnabled] = useState(entry?.enabled ?? true);
  // 新建任务的 ID 在一次对话框生命周期内保持稳定，失败重试幂等覆盖同一 cron 文件。
  const [newId] = useState(() => {
    if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
      return crypto.randomUUID().toLowerCase();
    }

    return `${Date.now().toString(16)}-${Math.random().toString(16).slice(2, 14)}`;
  });

  const valid = name.trim().length > 0
    && command.trim().length > 0
    && schedule.trim().split(/\s+/).length === 5;

  return (
    <Modal
      title={entry ? t("servers.cron.editTitle") : t("servers.cron.createTitle")}
      onClose={busy ? () => undefined : onClose}
      footer={(
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={busy}
            disabled={!valid}
            onClick={() => onSubmit({
              id: entry?.id ?? newId,
              name: name.trim(),
              schedule: schedule.trim(),
              command: command.trim(),
              enabled,
            })}
          >
            {t("common.save")}
          </Button>
        </>
      )}
    >
      <div className="f-stack">
        <FormField id="cron-name" label={t("servers.cron.name")} required>
          <Input value={name} autoFocus onChange={(event) => setName(event.target.value)} />
        </FormField>
        <FormField id="cron-preset" label={t("servers.cron.preset")}>
          <Select
            value=""
            onChange={(event) => {
              if (event.target.value) {
                setSchedule(event.target.value);
              }
            }}
          >
            <option value="">{t("servers.cron.presetPlaceholder")}</option>
            {PRESETS.map((preset) => (
              <option key={preset.schedule} value={preset.schedule}>
                {t(preset.key)} · {preset.schedule}
              </option>
            ))}
          </Select>
        </FormField>
        <FormField
          id="cron-schedule"
          label={t("servers.cron.schedule")}
          hint={t("servers.cron.scheduleHint")}
          required
        >
          <Input
            value={schedule}
            className="servers-mono"
            onChange={(event) => setSchedule(event.target.value)}
          />
        </FormField>
        <FormField id="cron-command" label={t("servers.cron.command")} hint={t("servers.cron.commandHint")} required>
          <Input
            value={command}
            className="servers-mono"
            onChange={(event) => setCommand(event.target.value)}
          />
        </FormField>
        <label className="servers-check-row">
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
          {t("servers.cron.enabled")}
        </label>
        <p className="servers-note">{t("servers.cron.rootHint")}</p>
      </div>
    </Modal>
  );
}
