import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, fieldError, settingsApi } from "@/api";
import type { PlatformSettings } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

type Props = {
  data: PlatformSettings;
  canWrite: boolean;
};

export function PlatformSettingsForm({ data, canWrite }: Props) {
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
  const [alertEnabled, setAlertEnabled] = useState(data.certificateAlerts.enabled);
  const [alertRecipients, setAlertRecipients] = useState(
    data.certificateAlerts.recipients.join(", "),
  );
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
    setAlertEnabled(data.certificateAlerts.enabled);
    setAlertRecipients(data.certificateAlerts.recipients.join(", "));
    setPassword("");
  }, [data]);

  const save = useMutation({
    mutationFn: () =>
      settingsApi.updatePlatform({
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
        certificateAlerts: {
          enabled: alertEnabled,
          recipients: alertRecipients
            .split(/[,;\n]/)
            .map((value) => value.trim())
            .filter(Boolean),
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
    mutationFn: () => settingsApi.testEmail(testTo.trim()),
    onSuccess: (result) => {
      setTestResult(result.success ? t("settings.testEmailSent") : t("settings.testEmailFailed"));
    },
    onError: (err) => {
      setTestResult(errorMessage(err));
    },
  });

  return (
    <div className="stack">
      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.tabPlatform")}</h2>
          </div>
        </header>
        <div className="section-body">
          <div className="form-grid">
            <Field
              label={t("settings.platformName")}
              htmlFor="platform-name"
              error={fieldError(error, "platformName")}
            >
              <div className="field">
                <input
                  id="platform-name"
                  value={platformName}
                  onChange={(event) => setPlatformName(event.target.value)}
                  disabled={!canWrite}
                />
              </div>
            </Field>

            <Field
              label={t("settings.publicBaseUrl")}
              htmlFor="platform-base-url"
              error={fieldError(error, "publicBaseUrl")}
              hint={t("settings.publicBaseUrlHint")}
            >
              <div className="field">
                <input
                  id="platform-base-url"
                  value={publicBaseUrl}
                  onChange={(event) => setPublicBaseUrl(event.target.value)}
                  disabled={!canWrite}
                  placeholder="https://cardo.example.com"
                />
              </div>
            </Field>
          </div>
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.smtp")}</h2>
          </div>
          <label className="check">
            <input
              type="checkbox"
              checked={smtpEnabled}
              onChange={(event) => setSmtpEnabled(event.target.checked)}
              disabled={!canWrite}
            />
            <span>{t("settings.smtpEnabled")}</span>
          </label>
        </header>
        <div className="section-body">
          <div className="form-grid">
            <Field
              label={t("settings.smtpHost")}
              htmlFor="smtp-host"
              error={fieldError(error, "smtp.host")}
            >
              <div className="field">
                <input
                  id="smtp-host"
                  value={host}
                  onChange={(event) => setHost(event.target.value)}
                  disabled={!canWrite || !smtpEnabled}
                />
              </div>
            </Field>
            <Field label={t("settings.smtpPort")} htmlFor="smtp-port">
              <div className="field">
                <input
                  id="smtp-port"
                  type="number"
                  min={1}
                  value={port}
                  onChange={(event) => setPort(event.target.value)}
                  disabled={!canWrite || !smtpEnabled}
                />
              </div>
            </Field>
            <Field label={t("settings.smtpUser")} htmlFor="smtp-user">
              <div className="field">
                <input
                  id="smtp-user"
                  value={user}
                  onChange={(event) => setUser(event.target.value)}
                  disabled={!canWrite || !smtpEnabled}
                />
              </div>
            </Field>
            <Field
              label={t("settings.smtpPassword")}
              htmlFor="smtp-password"
              hint={t("settings.smtpPasswordHint")}
            >
              <div className="field">
                <input
                  id="smtp-password"
                  type="password"
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                  disabled={!canWrite || !smtpEnabled}
                  autoComplete="new-password"
                />
              </div>
            </Field>
            <Field label={t("settings.smtpFrom")} htmlFor="smtp-from">
              <div className="field">
                <input
                  id="smtp-from"
                  type="email"
                  value={from}
                  onChange={(event) => setFrom(event.target.value)}
                  disabled={!canWrite || !smtpEnabled}
                />
              </div>
            </Field>
            <div className="field-group">
              <span className="field-label">{t("settings.smtpStartTls")}</span>
              <label className="check">
                <input
                  type="checkbox"
                  checked={startTls}
                  onChange={(event) => setStartTls(event.target.checked)}
                  disabled={!canWrite || !smtpEnabled}
                />
                <span>{t("settings.smtpStartTls")}</span>
              </label>
            </div>
          </div>

          {canWrite ? (
            <div className="row" style={{ marginTop: 16 }}>
              <div className="field" style={{ width: 260 }}>
                <input
                  value={testTo}
                  onChange={(event) => setTestTo(event.target.value)}
                  placeholder={t("settings.testEmailTo")}
                  type="email"
                />
              </div>
              <button
                type="button"
                className="btn"
                onClick={() => testEmail.mutate()}
                disabled={testEmail.isPending || !testTo.trim() || !smtpEnabled}
              >
                {testEmail.isPending ? t("common.loading") : t("settings.testEmail")}
              </button>
              {testResult ? <span className="muted">{testResult}</span> : null}
            </div>
          ) : null}
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.certificateAlerts")}</h2>
          </div>
          <label className="check">
            <input
              type="checkbox"
              checked={alertEnabled}
              onChange={(event) => setAlertEnabled(event.target.checked)}
              disabled={!canWrite}
            />
            <span>{t("settings.certificateAlertsEnabled")}</span>
          </label>
        </header>
        <div className="section-body">
          <Field
            label={t("settings.certificateAlertRecipients")}
            htmlFor="certificate-alert-recipients"
            hint={t("settings.certificateAlertRecipientsHint")}
          >
            <div className="field">
              <textarea
                id="certificate-alert-recipients"
                rows={2}
                value={alertRecipients}
                onChange={(event) => setAlertRecipients(event.target.value)}
                disabled={!canWrite || !alertEnabled}
                placeholder="ops@example.com, security@example.com"
              />
            </div>
          </Field>
          {alertEnabled && !smtpEnabled ? (
            <p className="hint">{t("settings.certificateAlertsSmtpHint")}</p>
          ) : null}
        </div>
      </section>

      {canWrite ? (
        <div className="form-actions">
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => save.mutate()}
            disabled={save.isPending}
          >
            {save.isPending ? t("common.saving") : t("settings.savePlatform")}
          </button>
        </div>
      ) : null}
    </div>
  );
}
