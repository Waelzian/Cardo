import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, fieldError, settingsApi } from "@/panel/api";
import type { PlatformSettings } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  data: PlatformSettings;
  canWrite: boolean;
};

export function ControlSettingsForm({ data, canWrite }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [platformName, setPlatformName] = useState(data.platformName);
  const [publicBaseUrl, setPublicBaseUrl] = useState(data.publicBaseUrl ?? "");
  const [smtpEnabled, setSmtpEnabled] = useState(data.smtp.enabled);
  const [host, setHost] = useState(data.smtp.host ?? "");
  const [port, setPort] = useState(String(data.smtp.port || 587));
  const [user, setUser] = useState(data.smtp.user ?? "");
  const [password, setPassword] = useState("");
  const [from, setFrom] = useState(data.smtp.from ?? "");
  const [startTls, setStartTls] = useState(data.smtp.useStartTls);
  const [platformAlertEnabled, setPlatformAlertEnabled] = useState(data.platformAlerts.enabled);
  const [platformAlertRecipients, setPlatformAlertRecipients] = useState(
    data.platformAlerts.recipients.join(", "),
  );
  const [platformAlertWebhook, setPlatformAlertWebhook] = useState(data.platformAlerts.webhookUrl ?? "");
  const [testTo, setTestTo] = useState("");
  const [error, setError] = useState<unknown>(null);
  const [testResult, setTestResult] = useState<string | null>(null);

  useEffect(() => {
    setPlatformName(data.platformName);
    setPublicBaseUrl(data.publicBaseUrl ?? "");
    setSmtpEnabled(data.smtp.enabled);
    setHost(data.smtp.host ?? "");
    setPort(String(data.smtp.port || 587));
    setUser(data.smtp.user ?? "");
    setFrom(data.smtp.from ?? "");
    setStartTls(data.smtp.useStartTls);
    setPlatformAlertEnabled(data.platformAlerts.enabled);
    setPlatformAlertRecipients(data.platformAlerts.recipients.join(", "));
    setPlatformAlertWebhook(data.platformAlerts.webhookUrl ?? "");
    setPassword("");
  }, [data]);

  const save = useMutation({
    mutationFn: () =>
      settingsApi.updateControl({
        platformName: platformName.trim(),
        publicBaseUrl: publicBaseUrl.trim(),
        smtp: smtpEnabled
          ? {
              enabled: true,
              host: host.trim() || null,
              port: Number(port) || 587,
              user: user.trim() || null,
              password: password || null,
              from: from.trim() || null,
              useStartTls: startTls,
            }
          : null,
        platformAlerts: {
          enabled: platformAlertEnabled,
          recipients: platformAlertRecipients
            .split(/[,;\n]/)
            .map((value) => value.trim())
            .filter(Boolean),
          webhookUrl: platformAlertWebhook.trim() || null,
        },
      }),
    onSuccess: () => {
      notify("success", t("settings.saved"));
      setError(null);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  const testEmail = useMutation({
    mutationFn: () => settingsApi.testControlEmail(testTo.trim()),
    onSuccess: (result) => {
      setTestResult(result.success ? t("settings.testEmailSent") : t("settings.testEmailFailed"));
    },
    onError: (err) => {
      setTestResult(errorMessage(err));
    },
  });

  return (
    <div>
      <WorkspaceSection title={t("settings.controlTitle")} description={t("settings.controlHint")}>
        <div className="f-form-grid">
          <FormField id="platform-name" label={t("settings.platformName")} error={fieldError(error, "platformName")}>
            <Input value={platformName} onChange={(event) => setPlatformName(event.target.value)} disabled={!canWrite} />
          </FormField>
          <FormField id="platform-base-url" label={t("settings.publicBaseUrl")}
            hint={t("settings.publicBaseUrlHint")} error={fieldError(error, "publicBaseUrl")}>
            <Input value={publicBaseUrl} onChange={(event) => setPublicBaseUrl(event.target.value)}
              disabled placeholder="https://cardo.example.com" />
          </FormField>
        </div>
      </WorkspaceSection>

      <WorkspaceSection title={t("settings.alertSmtp")}>
        <div className="f-form-grid">
          <FormField id="smtp-enabled" label={t("settings.smtpEnabled")}>
            <Checkbox checked={smtpEnabled} onChange={(event) => setSmtpEnabled(event.target.checked)}
              disabled={!canWrite} />
          </FormField>
          <FormField id="smtp-host" label={t("settings.smtpHost")} error={fieldError(error, "smtp.host")}>
            <Input value={host} onChange={(event) => setHost(event.target.value)}
              disabled={!canWrite || !smtpEnabled} />
          </FormField>
          <FormField id="smtp-port" label={t("settings.smtpPort")}>
            <Input type="number" min={1} value={port} onChange={(event) => setPort(event.target.value)}
              disabled={!canWrite || !smtpEnabled} />
          </FormField>
          <FormField id="smtp-user" label={t("settings.smtpUser")}>
            <Input value={user} onChange={(event) => setUser(event.target.value)}
              disabled={!canWrite || !smtpEnabled} />
          </FormField>
          <FormField id="smtp-password" label={t("settings.smtpPassword")} hint={t("settings.smtpPasswordHint")}>
            <Input type="password" value={password} onChange={(event) => setPassword(event.target.value)}
              disabled={!canWrite || !smtpEnabled} autoComplete="new-password" />
          </FormField>
          <FormField id="smtp-from" label={t("settings.smtpFrom")}>
            <Input type="email" value={from} onChange={(event) => setFrom(event.target.value)}
              disabled={!canWrite || !smtpEnabled} />
          </FormField>
          <FormField id="smtp-starttls" label={t("settings.smtpStartTls")}>
            <Checkbox checked={startTls} onChange={(event) => setStartTls(event.target.checked)}
              disabled={!canWrite || !smtpEnabled} />
          </FormField>
        </div>

        {canWrite ? (
          <div className="f-inline-form">
            <FormField id="smtp-test-to" label={t("settings.testEmailTo")}>
              <Input type="email" value={testTo} onChange={(event) => setTestTo(event.target.value)} />
            </FormField>
            <Button onClick={() => testEmail.mutate()} busy={testEmail.isPending}
              disabled={!testTo.trim() || !smtpEnabled}>
              {testEmail.isPending ? t("common.loading") : t("settings.testEmail")}
            </Button>
            {testResult ? <span className="f-inline-form__status" role="status">{testResult}</span> : null}
          </div>
        ) : null}
      </WorkspaceSection>

      <details className="f-details" open={data.platformAlerts.enabled}>
        <summary>{t("settings.platformAlertsLegacySummary")}</summary>
        <WorkspaceSection title={t("settings.platformAlerts")}>
          <div className="f-form-grid">
            <FormField id="platform-alerts-enabled" label={t("settings.platformAlertsEnabled")}>
              <Checkbox checked={platformAlertEnabled}
                onChange={(event) => setPlatformAlertEnabled(event.target.checked)}
                disabled={!canWrite} />
            </FormField>
            <FormField id="platform-alert-recipients" label={t("settings.platformAlertsRecipients")}
              hint={t("settings.platformAlertsRecipientsHint")} className="f-span-2">
              <Textarea rows={2} value={platformAlertRecipients}
                onChange={(event) => setPlatformAlertRecipients(event.target.value)}
                disabled={!canWrite || !platformAlertEnabled}
                placeholder="ops@example.com, security@example.com" />
            </FormField>
            <FormField id="platform-alert-webhook" label={t("settings.platformAlertsWebhook")}
              hint={t("settings.platformAlertsWebhookHint")} className="f-span-2">
              <Input type="url" value={platformAlertWebhook}
                onChange={(event) => setPlatformAlertWebhook(event.target.value)}
                disabled={!canWrite || !platformAlertEnabled}
                placeholder="https://hooks.example.com/cardo" />
            </FormField>
          </div>
          {platformAlertEnabled && !smtpEnabled && !platformAlertWebhook.trim()
            ? <p className="f-field__hint">{t("settings.platformAlertsRequired")}</p> : null}
        </WorkspaceSection>
      </details>

      {canWrite ? (
        <div className="f-workspace-footer">
          <div className="f-workspace-actions">
            <Button variant="primary" onClick={() => save.mutate()} busy={save.isPending}>
              {save.isPending ? t("common.saving") : t("settings.savePlatform")}
            </Button>
          </div>
        </div>
      ) : null}

      {error && !fieldError(error, "platformName") && !fieldError(error, "publicBaseUrl") && !fieldError(error, "smtp.host")
        ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}
    </div>
  );
}
