import { useI18n } from "@/shared/i18n/I18nProvider";
import { WorkspaceFields, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import type { SetupFieldErrors, SetupFormChange, SetupFormState } from "./setupTypes";
import "./setup.css";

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
    <WorkspaceSection title={t("setup.stepPlatform")}>
      <WorkspaceFields>
        <FormField id="setup-platform-name" label={t("setup.platformName")} error={errors.platformName}>
          <Input
            value={form.platformName}
            onChange={(event) => onChange("platformName", event.target.value)}
            autoFocus
            maxLength={64}
          />
        </FormField>
        <FormField
          id="setup-base-url"
          label={t("setup.publicBaseUrl")}
          hint={t("setup.publicBaseUrlHint")}
          error={errors.publicBaseUrl}
        >
          <Input
            value={form.publicBaseUrl}
            onChange={(event) => onChange("publicBaseUrl", event.target.value)}
          />
        </FormField>
      </WorkspaceFields>

      <div className="setup-actions">
        <Button variant="secondary" onClick={onBack}>{t("common.back")}</Button>
        <Button onClick={onNext} disabled={!form.platformName.trim() || !valid}>
          {t("common.next")}
        </Button>
      </div>
    </WorkspaceSection>
  );
}
