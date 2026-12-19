import type { AppManifestView } from "@/shared/api/types";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import type { useI18n } from "@/shared/i18n/I18nProvider";
import { ContainerResourcesFields, type ResourceDraft } from "./ContainerResourcesFields";
import { actionParameters, type ActionPortRow } from "./deploymentActionModel";

type Translate = ReturnType<typeof useI18n>["t"];

export function DeploymentActionFields({
  manifest,
  config,
  setConfig,
  secrets,
  setSecrets,
  existingSecretKeys,
  ports,
  setPorts,
  resources,
  setResources,
  t,
}: {
  manifest: AppManifestView;
  config: Record<string, string>;
  setConfig: (updater: (current: Record<string, string>) => Record<string, string>) => void;
  secrets: Record<string, string>;
  setSecrets: (updater: (current: Record<string, string>) => Record<string, string>) => void;
  existingSecretKeys: string[];
  ports: ActionPortRow[];
  setPorts: (updater: (current: ActionPortRow[]) => ActionPortRow[]) => void;
  resources: Record<string, ResourceDraft>;
  setResources: (updater: (current: Record<string, ResourceDraft>) => Record<string, ResourceDraft>) => void;
  t: Translate;
}) {
  const { config: configParams, secrets: secretParams } = actionParameters(manifest);
  const existingSecrets = new Set(existingSecretKeys);

  return (
    <>
      {configParams.map((parameter) => (
        <FormField key={parameter.key} id={`action-config-${parameter.key}`} label={parameter.label} required={parameter.required}>
          <Input
            id={`action-config-${parameter.key}`}
            type={parameter.type === "int" ? "number" : "text"}
            value={config[parameter.key] ?? ""}
            onChange={(event) => setConfig((current) => ({ ...current, [parameter.key]: event.target.value }))}
          />
        </FormField>
      ))}
      {secretParams.map((parameter) => (
        <FormField
          key={parameter.key}
          id={`action-secret-${parameter.key}`}
          label={parameter.label}
          required={parameter.required && !existingSecrets.has(parameter.key)}
          hint={existingSecrets.has(parameter.key) ? t("apps.wizard.secretHint") : undefined}
        >
          <Input
            id={`action-secret-${parameter.key}`}
            type="password"
            autoComplete="new-password"
            value={secrets[parameter.key] ?? ""}
            onChange={(event) => setSecrets((current) => ({ ...current, [parameter.key]: event.target.value }))}
          />
        </FormField>
      ))}
      {ports.length > 0 && (
        <fieldset className="apps-ports">
          <legend>{t("apps.wizard.ports")}</legend>
          <p className="f-field__hint">{t("apps.wizard.portHint")}</p>
          {ports.map((row, index) => {
            const trimmedIp = row.hostIp.trim().toLowerCase();
            const isAll = trimmedIp === "" || trimmedIp === "0.0.0.0" || trimmedIp === "::";
            const isLoopback = trimmedIp === "127.0.0.1" || trimmedIp === "::1" || trimmedIp === "localhost";
            const badgeTone = isAll ? "warning" : isLoopback ? "success" : "info";
            const badgeText = isAll
              ? t("apps.wizard.hostIpPublic")
              : isLoopback
                ? t("apps.wizard.hostIpLoopback")
                : t("apps.wizard.hostIpSpecific");
            return (
              <FormField
                key={row.key}
                id={`action-port-${row.key}`}
                label={t("apps.wizard.port", { container: row.containerName, port: row.portName })}
                hint={`${row.containerPort}/${row.protocol}`}
              >
                <div className="apps-port-row">
                  <Input
                    id={`action-port-ip-${row.key}`}
                    type="text"
                    aria-label={`${row.key} ${t("apps.wizard.hostIp")}`}
                    placeholder="127.0.0.1 / 0.0.0.0"
                    value={row.hostIp}
                    onChange={(event) => {
                      const value = event.target.value;
                      setPorts((current) => current.map((item, i) => i === index ? { ...item, hostIp: value } : item));
                    }}
                  />
                  <Input
                    id={`action-port-${row.key}`}
                    type="number"
                    min={1}
                    max={65535}
                    value={row.hostPort}
                    onChange={(event) => {
                      const value = event.target.value;
                      setPorts((current) => current.map((item, i) => i === index ? { ...item, hostPort: value } : item));
                    }}
                  />
                  <StatusBadge tone={badgeTone}>{badgeText}</StatusBadge>
                </div>
              </FormField>
            );
          })}
        </fieldset>
      )}
      <ContainerResourcesFields
        manifest={manifest}
        values={resources}
        onChange={setResources}
        t={t}
        idPrefix="action-res"
      />
    </>
  );
}
