import type { DeploymentInitialInstancePayload } from "@/panel/api/gateway";
import type { GatewayEndpointInput } from "@/shared/api/types";

export type DeploymentWizardState = {
  name: string;
  kind: "managed" | "external";
  identityMode: "cardo" | "native" | "hybrid";
  hostNodeId: string;
  regionLabel: string;
  longitude: string;
  latitude: string;
  sortOrder: number;
  adminKey: string;
  viewerKey: string;
  certificatePush: boolean;
  cardoAuthVersion: string;
  adminUrl: string;
  dataPlaneUrl: string;
  metricsUrl: string;
  laterByAgent: boolean;
  instanceName: string;
  agentMode: "external" | "sidecar" | "none";
  runtimeProvider: string;
  runtimeResourceRef: string;
  streamPortRangeStart: string;
  streamPortRangeEnd: string;
};

export function initialWizardState(): DeploymentWizardState {
  return {
    name: "",
    kind: "managed",
    identityMode: "cardo",
    hostNodeId: "",
    regionLabel: "",
    longitude: "",
    latitude: "",
    sortOrder: 0,
    adminKey: "",
    viewerKey: "",
    certificatePush: true,
    cardoAuthVersion: "",
    adminUrl: "http://127.0.0.1:9180",
    dataPlaneUrl: "",
    metricsUrl: "",
    laterByAgent: true,
    instanceName: "default",
    agentMode: "external",
    runtimeProvider: "",
    runtimeResourceRef: "",
    streamPortRangeStart: "",
    streamPortRangeEnd: "",
  };
}

export function normalizeKindChange(
  state: DeploymentWizardState,
  kind: "managed" | "external",
): DeploymentWizardState {
  return {
    ...state,
    kind,
    certificatePush: kind === "managed",
    agentMode: kind === "managed" ? (state.agentMode === "none" ? "external" : state.agentMode) : "none",
  };
}

export function coordinatesValid(longitude: string, latitude: string): boolean {
  if (!longitude.trim() && !latitude.trim()) return true;
  const lon = Number(longitude);
  const lat = Number(latitude);
  return Number.isFinite(lon) && Number.isFinite(lat)
    && lon >= -180 && lon <= 180 && lat >= -90 && lat <= 90;
}

function parseHttpUrl(
  value: string,
  role: GatewayEndpointInput["role"],
): GatewayEndpointInput | null {
  const text = value.trim();
  if (!text) return null;
  try {
    const url = new URL(text);
    if (url.protocol !== "http:" && url.protocol !== "https:") return null;
    const scheme = url.protocol === "https:" ? "https" : "http";
    const host = url.hostname.replace(/^\[|\]$/g, "");
    const port = url.port ? Number(url.port) : scheme === "https" ? 443 : 80;
    const resolvedRole = role === "http" && scheme === "https" ? "https" : role;
    const scope = role === "admin" || role === "metrics" ? "internal" : "public";
    return {
      role: resolvedRole,
      scheme,
      host,
      port,
      path: url.pathname === "/" ? "" : url.pathname,
      scope,
      enabled: true,
    };
  } catch {
    return null;
  }
}

export function parseStreamRange(startText: string, endText: string): {
  start: number | null;
  end: number | null;
  valid: boolean;
} {
  const start = startText.trim() ? Number(startText) : null;
  const end = endText.trim() ? Number(endText) : null;
  if (start === null && end === null) return { start, end, valid: true };
  const valid = start !== null && end !== null
    && Number.isInteger(start) && Number.isInteger(end)
    && start >= 1 && end <= 65535 && start <= end;
  return { start, end, valid };
}

export function buildInitialInstance(
  state: DeploymentWizardState,
): DeploymentInitialInstancePayload | undefined {
  if (state.laterByAgent) {
    return undefined;
  }

  const endpoints = [
    parseHttpUrl(state.adminUrl, "admin"),
    parseHttpUrl(state.metricsUrl, "metrics"),
    parseHttpUrl(state.dataPlaneUrl, "http"),
  ].filter((item): item is GatewayEndpointInput => item !== null);
  const range = parseStreamRange(state.streamPortRangeStart, state.streamPortRangeEnd);

  return {
    name: state.instanceName.trim() || "default",
    agentMode: state.kind === "managed" ? state.agentMode : "none",
    runtimeProvider: state.runtimeProvider.trim() || null,
    runtimeResourceRef: state.runtimeResourceRef.trim() || null,
    streamPortRangeStart: range.start,
    streamPortRangeEnd: range.end,
    endpoints,
  };
}

export function wizardStepValid(state: DeploymentWizardState, step: 1 | 2): boolean {
  if (step === 1) {
    return Boolean(state.name.trim()) && coordinatesValid(state.longitude, state.latitude);
  }

  const dataValid = !state.dataPlaneUrl.trim()
    || parseHttpUrl(state.dataPlaneUrl, "http") !== null;
  const metricsValid = state.laterByAgent
    || !state.metricsUrl.trim()
    || parseHttpUrl(state.metricsUrl, "metrics") !== null;
  const rangeValid = state.laterByAgent
    || parseStreamRange(state.streamPortRangeStart, state.streamPortRangeEnd).valid;

  return Boolean(state.name.trim())
    && Boolean(state.adminUrl.trim())
    && parseHttpUrl(state.adminUrl, "admin") !== null
    && Boolean(state.adminKey.trim())
    && Boolean(state.viewerKey.trim())
    && dataValid
    && metricsValid
    && rangeValid
    && coordinatesValid(state.longitude, state.latitude);
}
