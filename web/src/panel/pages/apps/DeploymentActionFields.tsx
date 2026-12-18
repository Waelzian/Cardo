import type {
  AppDeploymentPortSummary,
  AppManifestView,
  AppPortRequest,
} from "@/shared/api/types";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import type { useI18n } from "@/shared/i18n/I18nProvider";

type Translate = ReturnType<typeof useI18n>["t"];

export type ActionPortRow = {
  key: string;
  containerName: string;
  portName: string;
  containerPort: number;
  protocol: string;
  hostPort: string;
};

export function buildActionPortRows(
  manifest: AppManifestView,
  existing: AppDeploymentPortSummary[],
): ActionPortRow[] {
  const previous = new Map(existing.map((item) => [`${item.containerName}/${item.portName}`, item]));
  const containers = manifest.spec.containers ?? [];
  const processes = manifest.spec.processes ?? [];
  return [
    ...containers.flatMap((container) =>
      (container.ports ?? []).map((port) => toRow(container.name, port, previous))),
    ...processes.flatMap((process) =>
      (process.ports ?? []).map((port) => toRow(process.name, port, previous))),
  ];
}

function toRow(
  containerName: string,
  port: AppManifestView["spec"]["containers"][number]["ports"][number],
  previous: Map<string, AppDeploymentPortSummary>,
): ActionPortRow {
  const key = `${containerName}/${port.name}`;
  const old = previous.get(key);
  return {
    key,
    containerName,
    portName: port.name,
    containerPort: port.containerPort,
    protocol: port.protocol,
    hostPort: String(old?.hostPort ?? port.defaultHostPort ?? ""),
  };
}

export function buildActionPortRequests(rows: ActionPortRow[]): AppPortRequest[] {
  return rows.map((row) => ({
    containerName: row.containerName,
    portName: row.portName,
    hostPort: Number(row.hostPort),
  }));
}

export function actionParameters(manifest: AppManifestView) {
  const parameters = manifest.spec.parameters ?? [];
  return {
    config: parameters.filter((item) => item.type !== "secret"),
    secrets: parameters.filter((item) => item.type === "secret"),
  };
}

export function validateActionInputs(
  manifest: AppManifestView,
  config: Record<string, string>,
  secrets: Record<string, string>,
  existingSecretKeys: string[],
  ports: ActionPortRow[],
  t: Translate,
): string | null {
  const { config: configParams, secrets: secretParams } = actionParameters(manifest);
  for (const parameter of configParams) {
    if (parameter.required && !(config[parameter.key] ?? "").trim()) {
      return `${t("apps.wizard.parameter")}: ${parameter.label}`;
    }
  }

  const existingSecrets = new Set(existingSecretKeys);
  for (const parameter of secretParams) {
    const entered = secrets[parameter.key] ?? "";
    if (parameter.required && !existingSecrets.has(parameter.key) && entered.length === 0) {
      return `${t("apps.wizard.parameter")}: ${parameter.label}`;
    }
  }

  for (const row of ports) {
    const value = Number(row.hostPort);
    if (!Number.isInteger(value) || value < 1 || value > 65535) {
      return `${t("apps.wizard.ports")}: ${row.key}`;
    }
  }

  return null;
}

export function buildActionConfig(
  manifest: AppManifestView,
  config: Record<string, string>,
): Record<string, string> {
  const result: Record<string, string> = {};
  for (const parameter of actionParameters(manifest).config) {
    if (config[parameter.key] !== undefined) {
      result[parameter.key] = config[parameter.key];
    }
  }
  return result;
}

export function buildActionSecrets(
  manifest: AppManifestView,
  secrets: Record<string, string>,
): Record<string, string> {
  const result: Record<string, string> = {};
  for (const parameter of actionParameters(manifest).secrets) {
    const value = secrets[parameter.key];
    if (value !== undefined && value.length > 0) {
      result[parameter.key] = value;
    }
  }
  return result;
}

export function DeploymentActionFields({
  manifest,
  config,
  setConfig,
  secrets,
  setSecrets,
  existingSecretKeys,
  ports,
  setPorts,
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
          {ports.map((row, index) => (
            <FormField
              key={row.key}
              id={`action-port-${row.key}`}
              label={t("apps.wizard.port", { container: row.containerName, port: row.portName })}
              hint={`${row.containerPort}/${row.protocol}`}
            >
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
            </FormField>
          ))}
        </fieldset>
      )}
    </>
  );
}
