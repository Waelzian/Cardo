import type {
  AppDeploymentPortSummary,
  AppManifestView,
  AppOperationPayload,
  AppPortRequest,
} from "@/shared/api/types";
import type { useI18n } from "@/shared/i18n/I18nProvider";
import { buildResourceOverridesPayload, validateResourceDrafts, type ResourceDraft } from "./ContainerResourcesFields";

type Translate = ReturnType<typeof useI18n>["t"];

export type ActionPortRow = {
  key: string;
  containerName: string;
  portName: string;
  containerPort: number;
  protocol: string;
  hostPort: string;
  hostIp: string;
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
    hostIp: old?.hostIp ?? port.defaultHostIp ?? "0.0.0.0",
  };
}

export function buildActionPortRequests(rows: ActionPortRow[]): AppPortRequest[] {
  return rows.map((row) => ({
    containerName: row.containerName,
    portName: row.portName,
    hostPort: Number(row.hostPort),
    hostIp: row.hostIp.trim() || "0.0.0.0",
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
  resources: Record<string, ResourceDraft>,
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
    if (!row.hostIp.trim()) {
      return `${t("apps.wizard.hostIp")}: ${row.key}`;
    }
  }

  return validateResourceDrafts(manifest, resources, t);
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

export function buildOperationPayload(input: {
  kind: "upgrade" | "reconfigure" | "rollback" | "remove";
  versionId: string;
  revisionId: string;
  purgeVolumes: boolean;
  manifest: AppManifestView | null;
  config: Record<string, string>;
  secrets: Record<string, string>;
  ports: ActionPortRow[];
  resources: Record<string, ResourceDraft>;
}): AppOperationPayload {
  switch (input.kind) {
    case "upgrade":
      return {
        action: "upgrade",
        packageVersionId: input.versionId,
        config: buildActionConfig(input.manifest!, input.config),
        secrets: buildActionSecrets(input.manifest!, input.secrets),
        ports: buildActionPortRequests(input.ports),
        resources: buildResourceOverridesPayload(input.manifest!, input.resources),
      };
    case "reconfigure":
      return {
        action: "reconfigure",
        config: buildActionConfig(input.manifest!, input.config),
        secrets: buildActionSecrets(input.manifest!, input.secrets),
        ports: buildActionPortRequests(input.ports),
        resources: buildResourceOverridesPayload(input.manifest!, input.resources),
      };
    case "rollback":
      return {
        action: "rollback",
        targetRevisionId: input.revisionId,
      };
    case "remove":
      return {
        action: "remove",
        purgeVolumes: input.purgeVolumes,
      };
  }
}
