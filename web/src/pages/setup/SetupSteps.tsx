import { useI18n } from "@/i18n/I18nProvider";

export function SetupSteps({ step }: { step: number }) {
  const { t } = useI18n();

  return (
    <div className="setup-steps">
      {[1, 2, 3].map((value) => (
        <span key={value} className={value === step ? "is-active" : value < step ? "is-done" : ""}>
          {value === 1
            ? t("setup.stepDatabase")
            : value === 2
              ? t("setup.stepPlatform")
              : t("setup.stepAdmin")}
        </span>
      ))}
    </div>
  );
}
