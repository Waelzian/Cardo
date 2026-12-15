import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, fieldError, settingsApi } from "@/panel/api";
import type { IdentityBrandingSettings } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  data: IdentityBrandingSettings;
  canWrite: boolean;
};

/**
 * 身份品牌：登录页、身份邮件与门户显示名。
 * 与控制面「平台设置」里的平台名是两处设置，不自动联动。
 */
export function BrandingSettingsForm({ data, canWrite }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [platformName, setPlatformName] = useState(data.platformName);
  const [smtpEnabled, setSmtpEnabled] = useState(data.smtp.enabled);
  const [host, setHost] = useState(data.smtp.host ?? "");
  const [port, setPort] = useState(String(data.smtp.port || 587));
  const [user, setUser] = useState(data.smtp.user ?? "");
  const [password, setPassword] = useState("");
  const [from, setFrom] = useState(data.smtp.from ?? "");
  const [startTls, setStartTls] = useState(data.smtp.useStartTls);
  const [testTo, setTestTo] = useState("");
  const [testResult, setTestResult] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    setPlatformName(data.platformName);
    setSmtpEnabled(data.smtp.enabled);
    setHost(data.smtp.host ?? "");
    setPort(String(data.smtp.port || 587));
    setUser(data.smtp.user ?? "");
    setFrom(data.smtp.from ?? "");
    setStartTls(data.smtp.useStartTls);
    setPassword("");
  }, [data]);

  const save = useMutation({
    mutationFn: () =>
      settingsApi.updateBranding({
        platformName: platformName.trim(),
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
    mutationFn: () => settingsApi.testIdentityEmail(testTo.trim()),
    onSuccess: (result) => {
      setTestResult(result.success ? t("settings.testEmailSent") : t("settings.testEmailFailed"));
    },
    onError: (err) => {
      setTestResult(errorMessage(err));
    },
  });

  return (
    <div>
      <WorkspaceSection
        title={t("settings.identityBrandingTitle")}
        description={t("settings.identityBrandingHint")}
      >
        <FormField
          id="identity-platform-name"
          label={t("settings.identityName")}
          error={fieldError(error, "platformName")}
        >
          <Input
            value={platformName}
            onChange={(event) => setPlatformName(event.target.value)}
            disabled={!canWrite}
          />
        </FormField>
      </WorkspaceSection>

      <WorkspaceSection title={t("settings.identitySmtp")}>
        <div className="f-form-grid">
          <FormField id="identity-smtp-enabled" label={t("settings.smtpEnabled")}>
            <Checkbox
              checked={smtpEnabled}
              onChange={(event) => setSmtpEnabled(event.target.checked)}
              disabled={!canWrite}
            />
          </FormField>
          <FormField id="identity-smtp-host" label={t("settings.smtpHost")} error={fieldError(error, "smtp.host")}>
            <Input
              value={host}
              onChange={(event) => setHost(event.target.value)}
              disabled={!canWrite || !smtpEnabled}
            />
          </FormField>
          <FormField id="identity-smtp-port" label={t("settings.smtpPort")}>
            <Input
              type="number"
              min={1}
              value={port}
              onChange={(event) => setPort(event.target.value)}
              disabled={!canWrite || !smtpEnabled}
            />
          </FormField>
          <FormField id="identity-smtp-user" label={t("settings.smtpUser")}>
            <Input
              value={user}
              onChange={(event) => setUser(event.target.value)}
              disabled={!canWrite || !smtpEnabled}
            />
          </FormField>
          <FormField id="identity-smtp-password" label={t("settings.smtpPassword")} hint={t("settings.smtpPasswordHint")}>
            <Input
              type="password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              disabled={!canWrite || !smtpEnabled}
              autoComplete="new-password"
            />
          </FormField>
          <FormField id="identity-smtp-from" label={t("settings.smtpFrom")}>
            <Input
              type="email"
              value={from}
              onChange={(event) => setFrom(event.target.value)}
              disabled={!canWrite || !smtpEnabled}
            />
          </FormField>
          <FormField id="identity-smtp-starttls" label={t("settings.smtpStartTls")}>
            <Checkbox
              checked={startTls}
              onChange={(event) => setStartTls(event.target.checked)}
              disabled={!canWrite || !smtpEnabled}
            />
          </FormField>
        </div>

        {canWrite ? (
          <div className="f-inline-form">
            <FormField id="identity-smtp-test-to" label={t("settings.testEmailTo")}>
              <Input type="email" value={testTo} onChange={(event) => setTestTo(event.target.value)} />
            </FormField>
            <Button
              onClick={() => testEmail.mutate()}
              busy={testEmail.isPending}
              disabled={!testTo.trim() || !smtpEnabled}
            >
              {testEmail.isPending ? t("common.loading") : t("settings.testEmail")}
            </Button>
            {testResult ? <span className="f-inline-form__status" role="status">{testResult}</span> : null}
          </div>
        ) : null}
      </WorkspaceSection>

      {canWrite ? (
        <div className="f-workspace-footer">
          <div className="f-workspace-actions">
            <Button variant="primary" onClick={() => save.mutate()} busy={save.isPending}>
              {save.isPending ? t("common.saving") : t("settings.saveBranding")}
            </Button>
          </div>
        </div>
      ) : null}

      {error && !fieldError(error, "platformName") && !fieldError(error, "smtp.host") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </div>
  );
}
