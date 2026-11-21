import { useI18n } from "@/i18n/I18nProvider";
import type { SetupFieldErrors, SetupFormChange, SetupFormState } from "./setupTypes";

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
    <div className="stack">
      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("setup.stepAdmin")}</h2>
          </div>
        </header>
        <div className="section-body">
          <div className="form-grid">
            <div className="field-group">
              <label htmlFor="setup-username">{t("setup.adminUserName")}</label>
              <div className="field">
                <input
                  id="setup-username"
                  value={form.userName}
                  onChange={(event) => onChange("userName", event.target.value)}
                  autoComplete="username"
                  autoFocus
                />
              </div>
              {errors.userName ? <span className="field-error">{errors.userName}</span> : null}
            </div>
            <div className="field-group">
              <label htmlFor="setup-display-name">{t("setup.adminDisplayName")}</label>
              <div className="field">
                <input
                  id="setup-display-name"
                  value={form.displayName}
                  onChange={(event) => onChange("displayName", event.target.value)}
                />
              </div>
            </div>
            <div className="field-group">
              <label htmlFor="setup-email">{t("setup.adminEmail")}</label>
              <div className="field">
                <input
                  id="setup-email"
                  type="email"
                  value={form.email}
                  onChange={(event) => onChange("email", event.target.value)}
                />
              </div>
              {errors.email ? <span className="field-error">{errors.email}</span> : null}
            </div>
            <div className="field-group">
              <label htmlFor="setup-password">{t("setup.adminPassword")}</label>
              <div className="field">
                <input
                  id="setup-password"
                  type="password"
                  value={form.password}
                  onChange={(event) => onChange("password", event.target.value)}
                  autoComplete="new-password"
                />
              </div>
              <span className="muted" style={{ fontSize: 10.5 }}>
                {t("setup.passwordHint", { min: minLength })}
              </span>
              {errors.password ? <span className="field-error">{errors.password}</span> : null}
            </div>
            <div className="field-group">
              <label htmlFor="setup-confirm">{t("auth.confirmPassword")}</label>
              <div className="field">
                <input
                  id="setup-confirm"
                  type="password"
                  value={form.confirm}
                  onChange={(event) => onChange("confirm", event.target.value)}
                  autoComplete="new-password"
                />
              </div>
              {form.confirm && form.password !== form.confirm ? (
                <span className="field-error">{t("auth.passwordMismatch")}</span>
              ) : null}
            </div>
          </div>
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("setup.smtpTitle")}</h2>
            <p>{t("setup.smtpHint")}</p>
          </div>
          <label className="check">
            <input
              type="checkbox"
              checked={form.smtpEnabled}
              onChange={(event) => onChange("smtpEnabled", event.target.checked)}
            />
            <span>{t("settings.smtpEnabled")}</span>
          </label>
        </header>
        {form.smtpEnabled ? (
          <div className="section-body form-grid">
            <div className="field-group">
              <label htmlFor="setup-smtp-host">{t("settings.smtpHost")}</label>
              <div className="field">
                <input
                  id="setup-smtp-host"
                  value={form.smtpHost}
                  onChange={(event) => onChange("smtpHost", event.target.value)}
                />
              </div>
              {errors.smtpHost ? <span className="field-error">{errors.smtpHost}</span> : null}
            </div>
            <div className="field-group">
              <label htmlFor="setup-smtp-port">{t("settings.smtpPort")}</label>
              <div className="field">
                <input
                  id="setup-smtp-port"
                  type="number"
                  value={form.smtpPort}
                  onChange={(event) => onChange("smtpPort", event.target.value)}
                />
              </div>
            </div>
            <div className="field-group">
              <label htmlFor="setup-smtp-user">{t("settings.smtpUser")}</label>
              <div className="field">
                <input
                  id="setup-smtp-user"
                  value={form.smtpUser}
                  onChange={(event) => onChange("smtpUser", event.target.value)}
                />
              </div>
            </div>
            <div className="field-group">
              <label htmlFor="setup-smtp-password">{t("settings.smtpPassword")}</label>
              <div className="field">
                <input
                  id="setup-smtp-password"
                  type="password"
                  value={form.smtpPassword}
                  onChange={(event) => onChange("smtpPassword", event.target.value)}
                  autoComplete="new-password"
                />
              </div>
            </div>
            <div className="field-group">
              <label htmlFor="setup-smtp-from">{t("settings.smtpFrom")}</label>
              <div className="field">
                <input
                  id="setup-smtp-from"
                  type="email"
                  value={form.smtpFrom}
                  onChange={(event) => onChange("smtpFrom", event.target.value)}
                />
              </div>
            </div>
            <label className="check">
              <input
                type="checkbox"
                checked={form.smtpStartTls}
                onChange={(event) => onChange("smtpStartTls", event.target.checked)}
              />
              <span>{t("settings.smtpStartTls")}</span>
            </label>
          </div>
        ) : null}
      </section>

      <div className="row">
        <button type="button" className="btn" onClick={onBack}>
          {t("common.back")}
        </button>
        <button
          type="button"
          className="btn btn-primary"
          onClick={onComplete}
          disabled={completing || !canSubmit}
        >
          {completing ? t("setup.completing") : t("setup.complete")}
        </button>
      </div>
    </div>
  );
}
