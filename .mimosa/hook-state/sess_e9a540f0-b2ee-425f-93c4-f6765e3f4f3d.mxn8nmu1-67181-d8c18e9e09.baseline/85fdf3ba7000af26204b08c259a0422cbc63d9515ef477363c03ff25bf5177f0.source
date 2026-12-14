import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { AlertRule, AlertRulePayload, Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ALERT_COMPARATORS, ALERT_METRICS } from "./alertFormat";

type Props = {
  rule: AlertRule | null;
  servers: Server[];
  onClose: () => void;
  onSaved: () => void;
};

export function AlertRuleDialog({ rule, servers, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(rule?.name ?? "");
  const [metric, setMetric] = useState(rule?.metric ?? "cpu.used_percent");
  const [comparator, setComparator] = useState(rule?.comparator ?? "gt");
  const [threshold, setThreshold] = useState(String(rule?.threshold ?? 90));
  const [durationMinutes, setDurationMinutes] = useState(String((rule?.durationSeconds ?? 0) / 60));
  const [scopeMode, setScopeMode] = useState(rule?.scopeMode ?? "all");
  const [scopeValue, setScopeValue] = useState(rule?.scopeValue ?? "");
  const [emailEnabled, setEmailEnabled] = useState(rule?.emailEnabled ?? false);
  const [emailRecipients, setEmailRecipients] = useState(rule?.emailRecipients ?? "");
  const [webhookEnabled, setWebhookEnabled] = useState(rule?.webhookEnabled ?? false);
  const [webhookUrl, setWebhookUrl] = useState(rule?.webhookUrl ?? "");
  const [silenceMinutes, setSilenceMinutes] = useState(String(rule?.silenceMinutes ?? 30));
  const [enabled, setEnabled] = useState(rule?.enabled ?? true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const errorText = errorMessage;

  async function submit() {
    const thresholdValue = Number(threshold);
    const duration = Number(durationMinutes);
    const silence = Number(silenceMinutes);

    if (!name.trim() || !Number.isFinite(thresholdValue) || duration < 0 || silence < 0) {
      setError(t("alert.form.invalid"));
      return;
    }

    const payload: AlertRulePayload = {
      name: name.trim(),
      metric,
      comparator,
      threshold: thresholdValue,
      durationSeconds: Math.round(duration * 60),
      scopeMode,
      scopeValue: scopeMode === "all" ? null : scopeValue.trim() || null,
      emailEnabled,
      emailRecipients: emailEnabled ? emailRecipients.trim() || null : null,
      webhookEnabled,
      webhookUrl: webhookEnabled ? webhookUrl.trim() || null : null,
      silenceMinutes: Math.round(silence),
      enabled,
    };

    setBusy(true);
    setError(null);
    try {
      if (rule) {
        await serversApi.updateAlertRule(rule.id, payload);
      } else {
        await serversApi.createAlertRule(payload);
      }

      notify("success", t(rule ? "alert.saved" : "alert.created"));
      onSaved();
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      title={t(rule ? "alert.editTitle" : "alert.createTitle")}
      description={t("alert.formHint")}
      wide
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} onClick={() => void submit()}>
            {t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="alert-name" label={t("alert.name")} className="f-span-2">
          <Input value={name} onChange={(event) => setName(event.target.value)} maxLength={100} />
        </FormField>
        <FormField id="alert-metric" label={t("alert.metric")}>
          <Select value={metric} onChange={(event) => setMetric(event.target.value)}>
            {ALERT_METRICS.map((item) => (
              <option key={item.key} value={item.key}>{t(item.labelKey)}</option>
            ))}
          </Select>
        </FormField>
        <FormField id="alert-comparator" label={t("alert.comparator")}>
          <Select value={comparator} onChange={(event) => setComparator(event.target.value)}>
            {ALERT_COMPARATORS.map((item) => (
              <option key={item.key} value={item.key}>{item.symbol} {t(item.labelKey)}</option>
            ))}
          </Select>
        </FormField>
        <FormField id="alert-threshold" label={t("alert.threshold")}>
          <Input type="number" value={threshold} onChange={(event) => setThreshold(event.target.value)} />
        </FormField>
        <FormField id="alert-duration" label={t("alert.durationMinutes")}>
          <Input type="number" min={0} value={durationMinutes} onChange={(event) => setDurationMinutes(event.target.value)} />
        </FormField>
        <FormField id="alert-scope" label={t("alert.scope")}>
          <Select value={scopeMode} onChange={(event) => {
            setScopeMode(event.target.value);
            setScopeValue("");
          }}>
            <option value="all">{t("alert.scope.all")}</option>
            <option value="server">{t("alert.scope.server")}</option>
            <option value="tag">{t("alert.scope.tag")}</option>
          </Select>
        </FormField>
        <FormField id="alert-scope-value" label={t(scopeMode === "tag" ? "alert.scopeTag" : "alert.scopeServer")}>
          {scopeMode === "server" ? (
            <Select value={scopeValue} onChange={(event) => setScopeValue(event.target.value)}>
              <option value="">{t("alert.scopeChoose")}</option>
              {servers.map((server) => (
                <option key={server.id} value={server.id}>{server.name}</option>
              ))}
            </Select>
          ) : (
            <Input
              value={scopeValue}
              disabled={scopeMode === "all"}
              onChange={(event) => setScopeValue(event.target.value)}
              placeholder={scopeMode === "tag" ? t("alert.scopeTagPlaceholder") : ""}
            />
          )}
        </FormField>
        <FormField id="alert-silence" label={t("alert.silenceMinutes")}>
          <Input type="number" min={0} value={silenceMinutes} onChange={(event) => setSilenceMinutes(event.target.value)} />
        </FormField>
      </div>

      <div className="f-stack" style={{ marginBlockStart: "var(--c-space-4)" }}>
        <label className="f-check-option">
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
          <span>{t("alert.enabled")}</span>
        </label>
        <label className="f-check-option">
          <Checkbox checked={emailEnabled} onChange={(event) => setEmailEnabled(event.target.checked)} />
          <span>{t("alert.emailEnabled")}</span>
        </label>
        {emailEnabled ? (
          <FormField id="alert-recipients" label={t("alert.recipients")} hint={t("alert.recipientsHint")}>
            <Input value={emailRecipients} onChange={(event) => setEmailRecipients(event.target.value)} />
          </FormField>
        ) : null}
        <label className="f-check-option">
          <Checkbox checked={webhookEnabled} onChange={(event) => setWebhookEnabled(event.target.checked)} />
          <span>{t("alert.webhookEnabled")}</span>
        </label>
        {webhookEnabled ? (
          <FormField id="alert-webhook" label={t("alert.webhookUrl")}>
            <Input value={webhookUrl} onChange={(event) => setWebhookUrl(event.target.value)} />
          </FormField>
        ) : null}
        {error ? <p className="f-form-error" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
