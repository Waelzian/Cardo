import { useI18n } from "@/shared/i18n/I18nProvider";
import "./setup.css";

export function SetupSteps({ step }: { step: number }) {
  const { t } = useI18n();
  const labels = [t("setup.stepDatabase"), t("setup.stepPlatform"), t("setup.stepAdmin")];

  return (
    <ol className="f-steps">
      {labels.map((label, index) => {
        const value = index + 1;
        return (
          <li
            key={label}
            className={value < step ? "is-done" : undefined}
            aria-current={value === step ? "step" : undefined}
          >
            <span className="f-step-index" aria-hidden="true">{value}</span>
            <span>{label}</span>
          </li>
        );
      })}
    </ol>
  );
}
