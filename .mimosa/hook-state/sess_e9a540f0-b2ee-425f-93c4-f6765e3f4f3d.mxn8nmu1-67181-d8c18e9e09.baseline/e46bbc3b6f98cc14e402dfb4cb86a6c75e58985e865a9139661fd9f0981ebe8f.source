import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { ApiError, errorMessage, fieldError, settingsApi } from "@/panel/api";
import type { SecuritySettings } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, CheckboxGroup, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

type Props = {
  data: SecuritySettings;
  canWrite: boolean;
};

export function SecuritySettingsForm({ data, canWrite }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [form, setForm] = useState<SecuritySettings>(data);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    setForm(data);
  }, [data]);

  const save = useMutation({
    mutationFn: () => settingsApi.updateSecurity(form),
    onSuccess: () => {
      notify("success", t("settings.saved"));
      setError(null);
    },
    onError: (err) => {
      setError(err);
      notify("error", lockoutMessage(err) ?? errorMessage(err));
    },
  });

  function update<K extends keyof SecuritySettings>(key: K, value: SecuritySettings[K]) {
    setForm((current) => ({ ...current, [key]: value }));
  }

  function lockoutMessage(err: unknown): string | null {
    if (!(err instanceof ApiError) || err.code !== "mfa_lockout_risk") {
      return null;
    }

    const users = Array.isArray(err.details?.affectedUsers)
      ? err.details.affectedUsers.filter((value): value is string => typeof value === "string")
      : [];

    return t("settings.mfaLockoutRisk", {
      count: users.length,
      users: users.join("、"),
    });
  }

  const num = (key: keyof SecuritySettings, label: MessageKey, min = 1) => (
    <FormField
      id={`security-${key}`}
      label={t(label)}
      error={fieldError(error, key)}
      key={key}
    >
      <Input
        type="number"
        min={min}
        value={form[key] as number}
        disabled={!canWrite}
        onChange={(event) => update(key, Number(event.target.value) as never)}
      />
    </FormField>
  );

  return (
    <div>
      <WorkspaceSection title={t("settings.registration")}>
        <FormField id="security-self-registration" label={t("settings.selfRegistration")}>
          <Checkbox
            checked={form.selfRegistrationEnabled}
            onChange={(event) => update("selfRegistrationEnabled", event.target.checked)}
            disabled={!canWrite}
          />
        </FormField>
      </WorkspaceSection>

      <WorkspaceSection title={t("settings.password")}>
        <div className="f-form-grid">
          {num("passwordMinLength", "settings.passwordMinLength", 6)}
          <CheckboxGroup legend={t("settings.password")}>
            <label className="f-check-option">
              <Checkbox checked={form.passwordRequireLetter} disabled={!canWrite}
                onChange={(event) => update("passwordRequireLetter", event.target.checked)} />
              <span>{t("settings.requireLetter")}</span>
            </label>
            <label className="f-check-option">
              <Checkbox checked={form.passwordRequireDigit} disabled={!canWrite}
                onChange={(event) => update("passwordRequireDigit", event.target.checked)} />
              <span>{t("settings.requireDigit")}</span>
            </label>
            <label className="f-check-option">
              <Checkbox checked={form.passwordRevokeOtherSessions} disabled={!canWrite}
                onChange={(event) => update("passwordRevokeOtherSessions", event.target.checked)} />
              <span>{t("settings.revokeOtherSessions")}</span>
            </label>
          </CheckboxGroup>
        </div>
      </WorkspaceSection>

      <WorkspaceSection title={t("settings.mfa")}>
        <div className="f-form-grid">
          <FormField id="security-mfa-policy" label={t("settings.mfaPolicy")} error={fieldError(error, "mfaPolicy")}>
            <Select
              value={form.mfaPolicy}
              disabled={!canWrite}
              onChange={(event) => update("mfaPolicy", event.target.value as SecuritySettings["mfaPolicy"])}
            >
              <option value="disabled">{t("settings.mfaDisabled")}</option>
              <option value="optional">{t("settings.mfaOptional")}</option>
              <option value="required">{t("settings.mfaRequired")}</option>
            </Select>
          </FormField>
          <CheckboxGroup legend={t("settings.mfa")}>
            <label className="f-check-option">
              <Checkbox checked={form.mfaTotpEnabled} disabled={!canWrite}
                onChange={(event) => update("mfaTotpEnabled", event.target.checked)} />
              <span>{t("settings.totpEnabled")}</span>
            </label>
            <label className="f-check-option">
              <Checkbox checked={form.mfaPasskeyEnabled} disabled={!canWrite}
                onChange={(event) => update("mfaPasskeyEnabled", event.target.checked)} />
              <span>{t("settings.passkeyEnabled")}</span>
            </label>
            <label className="f-check-option">
              <Checkbox checked={form.mfaPasskeySatisfies} disabled={!canWrite}
                onChange={(event) => update("mfaPasskeySatisfies", event.target.checked)} />
              <span>{t("settings.passkeySatisfies")}</span>
            </label>
          </CheckboxGroup>
        </div>
      </WorkspaceSection>

      <WorkspaceSection title={t("settings.lockout")}>
        <div className="f-form-grid">
          {num("lockoutMaxAttempts", "settings.lockoutMaxAttempts")}
          {num("lockoutDurationMinutes", "settings.lockoutDuration")}
        </div>
      </WorkspaceSection>

      <WorkspaceSection title={t("settings.sessions")}>
        <div className="f-form-grid">
          {num("sessionLifetimeHours", "settings.sessionLifetime")}
          {num("sessionAbsoluteLifetimeHours", "settings.sessionAbsoluteLifetime")}
          {num("sessionAdminAbsoluteLifetimeHours", "settings.sessionAdminAbsoluteLifetime")}
          {num("sessionStepUpWindowMinutes", "settings.stepUpWindow")}
          {num("invitationLifetimeHours", "settings.invitationLifetime")}
          {num("emailVerificationLifetimeHours", "settings.emailVerificationLifetime")}
        </div>
      </WorkspaceSection>

      {error ? <p className="f-form-error" role="alert">{lockoutMessage(error) ?? errorMessage(error)}</p> : null}

      {canWrite ? (
        <div className="f-workspace-footer">
          <div className="f-workspace-actions">
            <Button variant="primary" onClick={() => save.mutate()} busy={save.isPending}>
              {save.isPending ? t("common.saving") : t("settings.saveSecurity")}
            </Button>
          </div>
        </div>
      ) : null}
    </div>
  );
}
