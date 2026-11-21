import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, fieldError, settingsApi } from "@/api";
import type { SecuritySettings } from "@/api/types";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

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
      notify("error", errorMessage(err));
    },
  });

  function update<K extends keyof SecuritySettings>(key: K, value: SecuritySettings[K]) {
    setForm((current) => ({ ...current, [key]: value }));
  }

  const num = (key: keyof SecuritySettings, label: MessageKey, min = 1) => (
    <NumberField
      id={`security-${key}`}
      label={t(label)}
      value={form[key] as number}
      min={min}
      disabled={!canWrite}
      error={fieldError(error, key)}
      onChange={(value) => update(key, value as never)}
    />
  );

  return (
    <div className="stack">
      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.registration")}</h2>
          </div>
        </header>
        <div className="section-body">
          <label className="check">
            <input
              type="checkbox"
              checked={form.selfRegistrationEnabled}
              onChange={(event) => update("selfRegistrationEnabled", event.target.checked)}
              disabled={!canWrite}
            />
            <span>{t("settings.selfRegistration")}</span>
          </label>
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.password")}</h2>
          </div>
        </header>
        <div className="section-body form-grid">
          {num("passwordMinLength", "settings.passwordMinLength", 6)}
          <div className="field-group">
            <span className="field-label">{t("settings.password")}</span>
            <label className="check">
              <input
                type="checkbox"
                checked={form.passwordRequireLetter}
                onChange={(event) => update("passwordRequireLetter", event.target.checked)}
                disabled={!canWrite}
              />
              <span>{t("settings.requireLetter")}</span>
            </label>
            <label className="check">
              <input
                type="checkbox"
                checked={form.passwordRequireDigit}
                onChange={(event) => update("passwordRequireDigit", event.target.checked)}
                disabled={!canWrite}
              />
              <span>{t("settings.requireDigit")}</span>
            </label>
            <label className="check">
              <input
                type="checkbox"
                checked={form.passwordRevokeOtherSessions}
                onChange={(event) => update("passwordRevokeOtherSessions", event.target.checked)}
                disabled={!canWrite}
              />
              <span>{t("settings.revokeOtherSessions")}</span>
            </label>
          </div>
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.mfa")}</h2>
          </div>
        </header>
        <div className="section-body">
          <div className="form-grid">
            <div className="field-group">
              <label htmlFor="security-mfa-policy">{t("settings.mfaPolicy")}</label>
              <div className="field">
                <select
                  id="security-mfa-policy"
                  value={form.mfaPolicy}
                  onChange={(event) =>
                    update("mfaPolicy", event.target.value as SecuritySettings["mfaPolicy"])
                  }
                  disabled={!canWrite}
                >
                  <option value="disabled">{t("settings.mfaDisabled")}</option>
                  <option value="optional">{t("settings.mfaOptional")}</option>
                  <option value="required">{t("settings.mfaRequired")}</option>
                </select>
              </div>
              {fieldError(error, "mfaPolicy") ? (
                <span className="field-error">{fieldError(error, "mfaPolicy")}</span>
              ) : null}
            </div>
            <div className="field-group">
              <span className="field-label">{t("settings.mfa")}</span>
              <label className="check">
                <input
                  type="checkbox"
                  checked={form.mfaTotpEnabled}
                  onChange={(event) => update("mfaTotpEnabled", event.target.checked)}
                  disabled={!canWrite}
                />
                <span>{t("settings.totpEnabled")}</span>
              </label>
              <label className="check">
                <input
                  type="checkbox"
                  checked={form.mfaPasskeyEnabled}
                  onChange={(event) => update("mfaPasskeyEnabled", event.target.checked)}
                  disabled={!canWrite}
                />
                <span>{t("settings.passkeyEnabled")}</span>
              </label>
              <label className="check">
                <input
                  type="checkbox"
                  checked={form.mfaPasskeySatisfies}
                  onChange={(event) => update("mfaPasskeySatisfies", event.target.checked)}
                  disabled={!canWrite}
                />
                <span>{t("settings.passkeySatisfies")}</span>
              </label>
            </div>
          </div>
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.lockout")}</h2>
          </div>
        </header>
        <div className="section-body form-grid">
          {num("lockoutMaxAttempts", "settings.lockoutMaxAttempts")}
          {num("lockoutDurationMinutes", "settings.lockoutDuration")}
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.sessions")}</h2>
          </div>
        </header>
        <div className="section-body form-grid">
          {num("sessionLifetimeHours", "settings.sessionLifetime")}
          {num("sessionAbsoluteLifetimeHours", "settings.sessionAbsoluteLifetime")}
          {num("sessionAdminAbsoluteLifetimeHours", "settings.sessionAdminAbsoluteLifetime")}
          {num("sessionStepUpWindowMinutes", "settings.stepUpWindow")}
          {num("invitationLifetimeHours", "settings.invitationLifetime")}
          {num("emailVerificationLifetimeHours", "settings.emailVerificationLifetime")}
        </div>
      </section>

      {error ? (
        <div className="notice notice--error" role="alert">
          {errorMessage(error)}
        </div>
      ) : null}

      {canWrite ? (
        <div className="form-actions">
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => save.mutate()}
            disabled={save.isPending}
          >
            {save.isPending ? t("common.saving") : t("settings.saveSecurity")}
          </button>
        </div>
      ) : null}
    </div>
  );
}

function NumberField({
  id,
  label,
  value,
  min,
  disabled,
  error,
  onChange,
}: {
  id: string;
  label: string;
  value: number;
  min: number;
  disabled: boolean;
  error: string | null;
  onChange: (value: number) => void;
}) {
  return (
    <div className="field-group">
      <label htmlFor={id}>{label}</label>
      <div className="field">
        <input
          id={id}
          type="number"
          min={min}
          value={value}
          disabled={disabled}
          onChange={(event) => onChange(Number(event.target.value))}
        />
      </div>
      {error ? <span className="field-error">{error}</span> : null}
    </div>
  );
}
