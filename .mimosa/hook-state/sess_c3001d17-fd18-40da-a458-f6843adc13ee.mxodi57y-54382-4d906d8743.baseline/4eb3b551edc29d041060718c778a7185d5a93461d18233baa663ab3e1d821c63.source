import { useI18n } from "@/shared/i18n/I18nProvider";
import { WorkspaceFields, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import type { SetupFieldErrors, SetupFormChange, SetupFormState } from "./setupTypes";
import "./setup.css";

export function SetupAdminStep({
  form,
  errors,
  minLength,
  passwordValid,
  completing,
  onChange,
  onBack,
  onComplete,
}: {
  form: SetupFormState;
  errors: SetupFieldErrors;
  minLength: number;
  passwordValid: boolean;
  completing: boolean;
  onChange: SetupFormChange;
  onBack: () => void;
  onComplete: () => void;
}) {
  const { t } = useI18n();
  const canSubmit =
    Boolean(form.userName.trim())
    && passwordValid
    && (!form.smtpEnabled || Boolean(form.smtpHost.trim()));

  return (
    <>
      <WorkspaceSection title={t("setup.stepAdmin")}>
        <WorkspaceFields>
          <FormField id="setup-username" label={t("setup.adminUserName")} error={errors.userName}>
            <Input
              value={form.userName}
              onChange={(event) => onChange("userName", event.target.value)}
              autoComplete="username"
              autoFocus
              maxLength={64}
            />
          </FormField>
          <FormField id="setup-display-name" label={t("setup.adminDisplayName")}>
            <Input
              value={form.displayName}
              onChange={(event) => onChange("displayName", event.target.value)}
              autoComplete="name"
              maxLength={128}
            />
          </FormField>
          <FormField id="setup-email" label={t("setup.adminEmail")} error={errors.email}>
            <Input
              type="email"
              value={form.email}
              onChange={(event) => onChange("email", event.target.value)}
              autoComplete="email"
            />
          </FormField>
          <FormField
            id="setup-password"
            label={t("setup.adminPassword")}
            hint={t("setup.passwordHint", { min: minLength })}
            error={errors.password}
          >
            <Input
              type="password"
              value={form.password}
              onChange={(event) => onChange("password", event.target.value)}
              autoComplete="new-password"
              minLength={minLength}
            />
          </FormField>
          <FormField
            id="setup-confirm"
            label={t("auth.confirmPassword")}
            error={form.confirm && form.password !== form.confirm ? t("auth.passwordMismatch") : undefined}
          >
            <Input
              type="password"
              value={form.confirm}
              onChange={(event) => onChange("confirm", event.target.value)}
              autoComplete="new-password"
            />
          </FormField>
        </WorkspaceFields>
      </WorkspaceSection>

      <WorkspaceSection title={t("setup.smtpTitle")} description={t("setup.smtpHint")}>
        <WorkspaceFields>
          <FormField
            id="setup-smtp-enabled"
            label={t("settings.smtpEnabled")}
            className="f-span-2"
          >
            <Checkbox
              checked={form.smtpEnabled}
              onChange={(event) => onChange("smtpEnabled", event.target.checked)}
            />
          </FormField>
        </WorkspaceFields>

        {form.smtpEnabled ? (
          <>
            <WorkspaceFields>
              <FormField id="setup-smtp-host" label={t("settings.smtpHost")} error={errors.smtpHost}>
                <Input
                  value={form.smtpHost}
                  onChange={(event) => onChange("smtpHost", event.target.value)}
                />
              </FormField>
              <FormField id="setup-smtp-port" label={t("settings.smtpPort")} error={errors.smtpPort}>
                <Input
                  type="number"
                  value={form.smtpPort}
                  onChange={(event) => onChange("smtpPort", event.target.value)}
                />
              </FormField>
              <FormField id="setup-smtp-user" label={t("settings.smtpUser")} error={errors.smtpUser}>
                <Input
                  value={form.smtpUser}
                  onChange={(event) => onChange("smtpUser", event.target.value)}
                  autoComplete="off"
                />
              </FormField>
              <FormField id="setup-smtp-password" label={t("settings.smtpPassword")}>
                <Input
                  type="password"
                  value={form.smtpPassword}
                  onChange={(event) => onChange("smtpPassword", event.target.value)}
                  autoComplete="new-password"
                />
              </FormField>
              <FormField
                id="setup-smtp-from"
                label={t("settings.smtpFrom")}
                error={errors.smtpFrom}
                className="f-span-2"
              >
                <Input
                  type="email"
                  value={form.smtpFrom}
                  onChange={(event) => onChange("smtpFrom", event.target.value)}
                />
              </FormField>
            </WorkspaceFields>
            <WorkspaceFields>
              <FormField
                id="setup-smtp-starttls"
                label={t("settings.smtpStartTls")}
                className="f-span-2"
              >
                <Checkbox
                  checked={form.smtpStartTls}
                  onChange={(event) => onChange("smtpStartTls", event.target.checked)}
                />
              </FormField>
            </WorkspaceFields>
          </>
        ) : null}
      </WorkspaceSection>

      <div className="setup-actions">
        <Button variant="secondary" onClick={onBack}>{t("common.back")}</Button>
        <Button busy={completing} disabled={!canSubmit} onClick={onComplete}>
          {completing ? t("setup.completing") : t("setup.complete")}
        </Button>
      </div>
    </>
  );
}
