import { useI18n } from "@/i18n/I18nProvider";
import type { SetupFieldErrors, SetupFormChange, SetupFormState } from "./setupTypes";

export function SetupPlatformStep({
  form,
  errors,
  valid,
  onChange,
  onBack,
  onNext,
}: {
  form: SetupFormState;
  errors: SetupFieldErrors;
  valid: boolean;
  onChange: SetupFormChange;
  onBack: () => void;
  onNext: () => void;
}) {
  const { t } = useI18n();

  return (
    <div className="stack">
      <div className="form-grid">
        <div className="field-group">
          <label htmlFor="setup-platform-name">{t("setup.platformName")}</label>
          <div className="field">
            <input
              id="setup-platform-name"
              value={form.platformName}
              onChange={(event) => onChange("platformName", event.target.value)}
              autoFocus
            />
          </div>
          {errors.platformName ? <span className="field-error">{errors.platformName}</span> : null}
        </div>
        <div className="field-group">
          <label htmlFor="setup-base-url">{t("setup.publicBaseUrl")}</label>
          <div className="field">
            <input
              id="setup-base-url"
              value={form.publicBaseUrl}
              onChange={(event) => onChange("publicBaseUrl", event.target.value)}
            />
          </div>
          <span className="muted" style={{ fontSize: 10.5 }}>
            {t("setup.publicBaseUrlHint")}
          </span>
          {errors.publicBaseUrl ? (
            <span className="field-error">{errors.publicBaseUrl}</span>
          ) : null}
        </div>
      </div>
      <div className="row">
        <button type="button" className="btn" onClick={onBack}>
          {t("common.back")}
        </button>
        <button
          type="button"
          className="btn btn-primary"
          onClick={onNext}
          disabled={!form.platformName.trim() || !valid}
        >
          {t("common.next")}
        </button>
      </div>
    </div>
  );
}
