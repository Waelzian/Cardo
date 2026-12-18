import { useRef, useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import { createIdempotencyKey } from "@/panel/api/servers/shared";
import type { CreateServerTaskPayload } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { TemplatePicker } from "./ops/TemplatePicker";
import { PROCESS_SIGNALS, SERVER_ACTIONS, actionKey } from "./serverFormat";

type Props = {
  serverIds: string[];
  serverNames?: { id: string; name: string }[];
  tag: string | null;
  onClose: () => void;
  onCreated: (taskId: string) => void;
};

/** 批量命令入口：手选服务器或当前标签二选一，可从模板库回填。 */
export function BatchCommandDialog({ serverIds, serverNames, tag, onClose, onCreated }: Props) {
  const { t } = useI18n();
  const [mode, setMode] = useState<"selected" | "tag">(serverIds.length > 0 ? "selected" : "tag");
  const [action, setAction] = useState("service.restart");
  const [target, setTarget] = useState("");
  const [signal, setSignal] = useState<string>("SIGTERM");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const pendingKeyRef = useRef<{ signature: string; key: string } | null>(null);

  const canSubmit = mode === "selected"
    ? serverIds.length > 0
    : Boolean(tag);
  const needsTarget = action !== "host.sync_inventory";
  const shownNames = serverNames?.slice(0, 50) ?? [];
  const remainingNames = serverIds.length - shownNames.length;

  async function submit() {
    if (!canSubmit || (needsTarget && !target.trim())) {
      return;
    }

    const payload: CreateServerTaskPayload = {
      action,
      target: target.trim() || "host",
      reason: reason.trim() || null,
      selector: mode === "selected"
        ? { serverIds, tag: null }
        : { serverIds: null, tag },
      parametersJson: action === "process.signal"
        ? JSON.stringify({ signal })
        : null,
    };

    const signature = JSON.stringify([
      payload.action,
      payload.target,
      payload.reason,
      payload.selector,
      payload.parametersJson,
    ]);
    if (!pendingKeyRef.current || pendingKeyRef.current.signature !== signature) {
      pendingKeyRef.current = { signature, key: createIdempotencyKey() };
    }

    setBusy(true);
    setError(null);
    try {
      const task = await serversApi.createTask(payload, pendingKeyRef.current.key);
      pendingKeyRef.current = null;
      onCreated(task.task.id);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      title={t("servers.batch.title")}
      description={t("servers.batch.subtitle")}
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={busy}
            disabled={!canSubmit || (needsTarget && !target.trim())}
            onClick={() => void submit()}
          >
            {t("servers.batch.submit")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="batch-target-mode" label={t("servers.batch.targetMode")}>
          <Select value={mode} onChange={(event) => setMode(event.target.value as "selected" | "tag")}>
            {serverIds.length > 0 ? (
              <option value="selected">
                {t("servers.batch.modeSelected", { count: serverIds.length })}
              </option>
            ) : null}
            {tag ? <option value="tag">{t("servers.batch.modeTag", { tag })}</option> : null}
          </Select>
        </FormField>

        {mode === "selected" && (shownNames.length > 0 || remainingNames > 0) ? (
          <div className="f-field">
            <span className="f-field__label">
              {t("servers.batch.targetList")} ({serverIds.length})
            </span>
            {shownNames.length > 0 ? (
              <ul
                className="servers-mono"
                style={{ maxHeight: "8rem", overflowY: "auto", margin: 0, paddingInlineStart: "1.2rem" }}
              >
                {shownNames.map((server) => (
                  <li key={server.id}>{server.name}</li>
                ))}
              </ul>
            ) : null}
            {remainingNames > 0 ? (
              <div className="f-field__hint">
                {t("servers.batch.targetMore", { count: remainingNames })}
              </div>
            ) : null}
          </div>
        ) : null}

        <TemplatePicker
          onApply={(template) => {
            setAction(template.action);
            setTarget(template.defaultTarget ?? "");
          }}
        />

        <FormField id="batch-action" label={t("servers.ops.action")}>
          <Select value={action} onChange={(event) => setAction(event.target.value)}>
            {SERVER_ACTIONS.map((item) => (
              <option key={item} value={item}>{t(actionKey(item))}</option>
            ))}
          </Select>
        </FormField>

        <FormField
          id="batch-target"
          label={t("servers.ops.target")}
          hint={needsTarget ? t("servers.batch.targetHint") : undefined}
        >
          <Input
            value={target}
            placeholder={t("servers.ops.targetPlaceholder")}
            onChange={(event) => setTarget(event.target.value)}
          />
        </FormField>

        {action === "process.signal" ? (
          <FormField id="batch-signal" label={t("servers.processes.signal")}>
            <Select value={signal} onChange={(event) => setSignal(event.target.value)}>
              {PROCESS_SIGNALS.map((item) => (
                <option key={item} value={item}>{item}</option>
              ))}
            </Select>
          </FormField>
        ) : null}

        <FormField id="batch-reason" label={t("servers.ops.reason")}>
          <Input
            value={reason}
            placeholder={t("servers.ops.reasonPlaceholder")}
            onChange={(event) => setReason(event.target.value)}
          />
        </FormField>

        <p className="f-field__hint">{t("servers.batch.concurrency")}</p>
        {error ? <p className="f-form-error" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
