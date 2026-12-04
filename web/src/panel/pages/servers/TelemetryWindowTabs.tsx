import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  TELEMETRY_WINDOWS,
  type TelemetryWindowKey,
} from "./telemetryWindow";

export function TelemetryWindowTabs({ value, onChange }: {
  value: TelemetryWindowKey;
  onChange: (key: TelemetryWindowKey) => void;
}) {
  const { t } = useI18n();

  return (
    <div className="telemetry-windows" role="group" aria-label={t("servers.telemetry.window.label")}>
      {TELEMETRY_WINDOWS.map((option) => (
        <button
          key={option.key}
          type="button"
          className="telemetry-windows__tab"
          aria-pressed={option.key === value}
          onClick={() => onChange(option.key)}
        >
          {t(option.labelKey)}
        </button>
      ))}
    </div>
  );
}
