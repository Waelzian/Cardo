import { StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { useDeployWizard } from "./useDeployWizard";

type Wizard = ReturnType<typeof useDeployWizard>;

export function WizardPortFields({ wizard }: { wizard: Wizard }) {
  const { t } = useI18n();
  if (wizard.portEntries.length === 0) return null;

  return (
    <fieldset className="apps-ports">
      <legend>{t("apps.wizard.ports")}</legend>
      <p className="f-field__hint">{t("apps.wizard.portHint")}</p>
      {wizard.portEntries.map((entry) => {
        const hostIp = wizard.hostIps[entry.key] ?? entry.defaultHostIp;
        const trimmedIp = hostIp.trim();
        const isPublic = trimmedIp === "" || trimmedIp === "0.0.0.0" || trimmedIp === "::";
        return (
          <FormField
            key={entry.key}
            id={`port-${entry.key}`}
            label={t("apps.wizard.port", { container: entry.containerName, port: entry.portName })}
            hint={`${entry.containerPort}/${entry.protocol}`}
          >
            <div className="apps-port-row">
              <Input
                id={`port-ip-${entry.key}`}
                type="text"
                aria-label={`${entry.key} ${t("apps.wizard.hostIp")}`}
                placeholder="127.0.0.1 / 0.0.0.0"
                value={hostIp}
                onChange={(event) => {
                  const value = event.target.value;
                  wizard.setHostIps((current) => ({ ...current, [entry.key]: value }));
                }}
              />
              <Input
                id={`port-${entry.key}`}
                type="number"
                min={1}
                max={65535}
                value={wizard.ports[entry.key] ?? ""}
                onChange={(event) => {
                  const value = Number(event.target.value);
                  wizard.setPorts((current) => ({ ...current, [entry.key]: value }));
                }}
              />
              <StatusBadge tone={isPublic ? "warning" : "success"}>
                {isPublic ? t("apps.wizard.hostIpPublic") : t("apps.wizard.hostIpLoopback")}
              </StatusBadge>
            </div>
          </FormField>
        );
      })}
    </fieldset>
  );
}
