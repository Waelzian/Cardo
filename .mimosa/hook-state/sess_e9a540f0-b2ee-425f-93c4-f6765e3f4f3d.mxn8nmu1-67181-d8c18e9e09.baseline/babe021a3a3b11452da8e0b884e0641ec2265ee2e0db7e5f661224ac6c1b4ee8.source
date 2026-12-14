import { useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { FormField, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PROCESS_SIGNALS } from "../serverFormat";

type Props = {
  pid: number;
  processName: string;
  busy: boolean;
  onConfirm: (signal: string) => void;
  onClose: () => void;
};

/** 结束进程的二次确认：默认 SIGTERM，SIGKILL 需要用户明确选择。 */
export function SignalDialog({ pid, processName, busy, onConfirm, onClose }: Props) {
  const { t } = useI18n();
  const [signal, setSignal] = useState<string>("SIGTERM");

  return (
    <Modal
      title={t("servers.processes.signalTitle")}
      onClose={busy ? () => undefined : onClose}
      footer={(
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button variant="danger" busy={busy} onClick={() => onConfirm(signal)}>
            {t("servers.processes.signalConfirm")}
          </Button>
        </>
      )}
    >
      <div className="f-stack">
        <p>{t("servers.processes.signalBody", { pid, name: processName })}</p>
        <FormField id="signal-kind" label={t("servers.processes.signal")}>
          <Select value={signal} onChange={(event) => setSignal(event.target.value)}>
            {PROCESS_SIGNALS.map((item) => (
              <option key={item} value={item}>{item}</option>
            ))}
          </Select>
        </FormField>
        {signal === "SIGKILL" ? (
          <p className="servers-note" role="status">{t("servers.processes.sigkillHint")}</p>
        ) : null}
      </div>
    </Modal>
  );
}
