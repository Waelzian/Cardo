import { Radio } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { RuntimeKind } from "./quickManifest";

export function RuntimeChoices({ runtime, onChange }: {
  runtime: RuntimeKind;
  onChange: (runtime: RuntimeKind) => void;
}) {
  const { t } = useI18n();

  return (
    <fieldset className="apps-quick-fieldset">
      <legend>{t("apps.quick.runtime")}</legend>
      <p className="f-field__hint">{t("apps.quick.runtimeHint")}</p>
      <div className="apps-runtime-options">
        <label className={`apps-runtime-option${runtime === "container" ? " is-selected" : ""}`}>
          <Radio
            name="quick-runtime"
            checked={runtime === "container"}
            onChange={() => onChange("container")}
          />
          <span className="apps-runtime-option__body">
            <strong>{t("apps.quick.runtime.container")}</strong>
            <small>{t("apps.quick.runtime.containerHint")}</small>
          </span>
        </label>
        <label className={`apps-runtime-option${runtime === "process" ? " is-selected" : ""}`}>
          <Radio
            name="quick-runtime"
            checked={runtime === "process"}
            onChange={() => onChange("process")}
          />
          <span className="apps-runtime-option__body">
            <strong>{t("apps.quick.runtime.process")}</strong>
            <small>{t("apps.quick.runtime.processHint")}</small>
          </span>
        </label>
      </div>
    </fieldset>
  );
}
