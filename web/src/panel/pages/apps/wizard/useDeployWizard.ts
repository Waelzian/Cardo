import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { useMutation, useQuery } from "@tanstack/react-query";
import { appsApi, errorMessage } from "@/panel/api";
import type {
  AppPackageDetail,
  AppManifestParameter,
  AppManifestView,
  AppPortRequest,
  CreateAppDeploymentPayload,
} from "@/shared/api/types";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  buildInitialResourceDrafts,
  buildResourceOverridesPayload,
  validateResourceDrafts,
  type ResourceDraft,
} from "../ContainerResourcesFields";

export type PortEntry = {
  key: string;
  containerName: string;
  portName: string;
  containerPort: number;
  protocol: string;
  defaultHostPort: number | null;
  defaultHostIp: string;
};

export function useDeployWizard(detail: AppPackageDetail) {
  const { t } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  // 从节点详情跳转过来时直接锁定该节点，避免再次手动寻找。
  const preselectNodeId = searchParams.get("nodeId") ?? "";
  const currentVersionId = detail.versions.find((item) => item.version === detail.summary.currentVersion)?.id
    ?? detail.versions[0]?.id
    ?? "";
  const [step, setStep] = useState(0);
  const [versionId, setVersionId] = useState(currentVersionId);
  const versionQuery = useQuery({
    queryKey: ["app-package-version", detail.summary.id, versionId],
    queryFn: () => appsApi.packages.getVersion(detail.summary.id, versionId),
    enabled: Boolean(versionId) && versionId !== currentVersionId,
    staleTime: 60_000,
  });
  const manifestText = versionId === currentVersionId
    ? detail.manifest
    : versionQuery.data?.manifest;
  const manifestLoading = Boolean(versionId) && !manifestText;
  const manifest = useMemo(
    () => JSON.parse(manifestText ?? detail.manifest) as AppManifestView,
    [manifestText, detail.manifest],
  );
  const [name, setName] = useState(`${detail.summary.slug}-${new Date().toISOString().slice(5, 10).replace("-", "")}`);
  const [config, setConfig] = useState<Record<string, string>>({});
  const [secrets, setSecrets] = useState<Record<string, string>>({});
  const [mode, setMode] = useState<"node" | "labels">("node");
  const [nodeId, setNodeId] = useState(preselectNodeId);
  const [tags, setTags] = useState("");
  const [ports, setPorts] = useState<Record<string, number>>({});
  const [hostIps, setHostIps] = useState<Record<string, string>>({});
  const [resources, setResources] = useState<Record<string, ResourceDraft>>({});
  const [error, setError] = useState<string | null>(null);

  const runtime = manifest.spec.runtime ?? "container";
  const portEntries = useMemo<PortEntry[]>(() => {
    const containers = manifest.spec.containers ?? [];
    const processes = manifest.spec.processes ?? [];
    return [
      ...containers.flatMap((container) =>
        (container.ports ?? []).map((port) => ({
          key: `${container.name}/${port.name}`,
          containerName: container.name,
          portName: port.name,
          containerPort: port.containerPort,
          protocol: port.protocol,
          defaultHostPort: port.defaultHostPort,
          defaultHostIp: port.defaultHostIp ?? "0.0.0.0",
        }))),
      ...processes.flatMap((process) =>
        (process.ports ?? []).map((port) => ({
          key: `${process.name}/${port.name}`,
          containerName: process.name,
          portName: port.name,
          containerPort: port.containerPort,
          protocol: port.protocol,
          defaultHostPort: port.defaultHostPort,
          defaultHostIp: port.defaultHostIp ?? "0.0.0.0",
        }))),
    ];
  }, [manifest]);

  const parameters = manifest.spec.parameters ?? [];

  useEffect(() => {
    if (!manifestText) return;
    const nextConfig: Record<string, string> = {};
    for (const parameter of parameters) {
      if (parameter.type !== "secret") {
        nextConfig[parameter.key] = parameter.default ?? "";
      }
    }
    const nextPorts: Record<string, number> = {};
    const nextHostIps: Record<string, string> = {};
    for (const entry of portEntries) {
      if (entry.defaultHostPort) {
        nextPorts[entry.key] = entry.defaultHostPort;
      }
      nextHostIps[entry.key] = entry.defaultHostIp;
    }
    setConfig(nextConfig);
    setPorts(nextPorts);
    setHostIps(nextHostIps);
    setResources(buildInitialResourceDrafts(manifest));
  }, [manifestText]);

  function validateVersion(): string | null {
    if (!versionId) return t("apps.wizard.step.version");
    if (manifestLoading) return t("common.loading");
    if (versionQuery.isError) return errorMessage(versionQuery.error);
    return null;
  }

  function validateConfig(): string | null {
    for (const parameter of parameters) {
      const value = parameter.type === "secret" ? secrets[parameter.key] : config[parameter.key];
      if (parameter.required && !value?.trim()) return `${t("apps.wizard.parameter")}: ${parameter.label}`;
    }
    return null;
  }

  function validatePlacement(): string | null {
    if (!name.trim()) return t("apps.wizard.name");
    for (const entry of portEntries) {
      const value = ports[entry.key];
      if (!value || value < 1 || value > 65535) return `${t("apps.wizard.ports")}: ${entry.key}`;
      if (!(hostIps[entry.key] ?? entry.defaultHostIp).trim()) return `${t("apps.wizard.hostIp")}: ${entry.key}`;
    }
    const resourceError = validateResourceDrafts(manifest, resources, t);
    if (resourceError) return resourceError;
    if (mode === "node" && !nodeId) return t("apps.wizard.needNode");
    return null;
  }

  function validateLocal(): string | null {
    return validateVersion() ?? validateConfig() ?? validatePlacement();
  }

  const mutation = useMutation({
    mutationFn: () => {
      const allowedConfig: Record<string, string> = {};
      const allowedSecrets: Record<string, string> = {};
      for (const parameter of parameters) {
        if (parameter.type === "secret") {
          const value = secrets[parameter.key];
          if (value !== undefined && value.length > 0) {
            allowedSecrets[parameter.key] = value;
          }
        } else {
          allowedConfig[parameter.key] = config[parameter.key] ?? parameter.default ?? "";
        }
      }

      const payload: CreateAppDeploymentPayload = {
        name: name.trim(),
        packageVersionId: versionId,
        placementMode: mode,
        nodeId: mode === "node" ? nodeId : null,
        tags: mode === "labels" ? tags.split(",").map((item) => item.trim()).filter(Boolean) : null,
        config: allowedConfig,
        secrets: allowedSecrets,
        ports: portEntries.map<AppPortRequest>((entry) => ({
          containerName: entry.containerName,
          portName: entry.portName,
          hostPort: ports[entry.key],
          hostIp: (hostIps[entry.key] ?? entry.defaultHostIp).trim() || "0.0.0.0",
        })),
        resources: buildResourceOverridesPayload(manifest, resources),
      };
      return appsApi.deployments.create(payload);
    },
    onSuccess: (deployment) => {
      notify("success", t("apps.wizard.created"));
      navigate(`/nodes/deployments/${deployment.summary.id}`);
    },
    onError: (err) => {
      setError(errorMessage(err));
      notify("error", errorMessage(err));
    },
  });

  function next() {
    const problem = step === 0
      ? validateVersion()
      : step === 1
        ? validateConfig()
        : validatePlacement();
    if (problem) {
      setError(problem);
      return;
    }
    setError(null);
    setStep((value) => Math.min(3, value + 1));
  }

  function back() {
    setError(null);
    setStep((value) => Math.max(0, value - 1));
  }

  return {
    manifest,
    runtime,
    parameters,
    portEntries,
    step,
    setStep,
    versionId,
    setVersionId,
    name,
    setName,
    config,
    setConfig,
    secrets,
    setSecrets,
    mode,
    setMode,
    nodeId,
    setNodeId,
    tags,
    setTags,
    ports,
    setPorts,
    hostIps,
    setHostIps,
    resources,
    setResources,
    error,
    next,
    back,
    submit: () => {
      const problem = validateLocal();
      if (problem) {
        setError(problem);
        return;
      }
      mutation.mutate();
    },
    isSubmitting: mutation.isPending,
    manifestLoading,
    versions: detail.versions,
    summary: detail.summary,
    parametersOf: (parameter: AppManifestParameter) => parameter,
  };
}
