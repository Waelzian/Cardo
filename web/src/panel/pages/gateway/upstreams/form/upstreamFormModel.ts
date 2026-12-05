import type { ClusterPayload } from "@/panel/api";
import type { UpstreamCluster } from "@/shared/api/types";

export const UPSTREAM_SCHEMES = [
  "http", "https", "grpc", "grpcs", "ws", "wss", "kafka", "tcp", "udp", "tls",
];
export const LOAD_BALANCERS = ["roundrobin", "least_conn", "chash", "ewma"];
export const HASH_ONS = ["vars", "header", "cookie", "consumer"];
export const HEALTH_CHECK_TYPES = ["http", "https", "tcp"];

export function healthTypesForScheme(scheme: string): string[] {
  if (scheme === "udp") {
    return [];
  }

  if (["tcp", "tls", "kafka"].includes(scheme)) {
    return ["tcp"];
  }

  if (["https", "wss", "grpcs"].includes(scheme)) {
    return ["https", "tcp"];
  }

  return ["http", "https", "tcp"];
}

export function defaultHealthType(scheme: string): string {
  return healthTypesForScheme(scheme)[0] ?? "http";
}

export type UpstreamFormState = {
  name: string;
  description: string;
  scheme: string;
  lbType: string;
  hashOn: string;
  hashKey: string;
  passHost: string;
  upstreamHost: string;
  connectTimeout: number;
  sendTimeout: number;
  readTimeout: number;
  retries: number;
  retryTimeout: string;
  healthCheckEnabled: boolean;
  healthCheckType: string;
  healthCheckPath: string;
  healthCheckInterval: number;
  healthCheckTimeout: number;
  healthCheckHealthy: number;
  healthCheckUnhealthy: number;
  passiveHealthCheckEnabled: boolean;
  passiveHealthyHttpStatuses: string;
  passiveUnhealthyHttpStatuses: string;
  passiveHealthySuccesses: number;
  passiveUnhealthyHttpFailures: number;
  passiveUnhealthyTcpFailures: number;
  passiveUnhealthyTimeouts: number;
  keepalivePoolSize: number;
  keepalivePoolIdleTimeout: number;
  keepalivePoolRequests: number;
  warmUpEnabled: boolean;
  warmUpSeconds: number;
  warmUpMinWeightPercent: number;
  tlsVerify: "" | "true" | "false";
  tlsClientCertBindingId: string;
  tlsCaCerts: string;
  clearTlsCa: boolean;
};

export function initialUpstreamForm(cluster: UpstreamCluster | null): UpstreamFormState {
  return {
    name: cluster?.name ?? "",
    description: cluster?.description ?? "",
    scheme: cluster?.scheme ?? "http",
    lbType: cluster?.lbType ?? "roundrobin",
    hashOn: cluster?.hashOn ?? "vars",
    hashKey: cluster?.hashKey ?? "",
    passHost: cluster?.passHost ?? "node",
    upstreamHost: cluster?.upstreamHost ?? "",
    connectTimeout: cluster?.connectTimeout ?? 6,
    sendTimeout: cluster?.sendTimeout ?? 60,
    readTimeout: cluster?.readTimeout ?? 60,
    retries: cluster?.retries ?? 1,
    retryTimeout: cluster?.retryTimeout === null || cluster?.retryTimeout === undefined
      ? ""
      : String(cluster.retryTimeout),
    healthCheckEnabled: cluster?.healthCheckEnabled ?? false,
    healthCheckType: cluster?.healthCheckType ?? defaultHealthType(cluster?.scheme ?? "http"),
    healthCheckPath: cluster?.healthCheckPath ?? "/",
    healthCheckInterval: cluster?.healthCheckInterval ?? 5,
    healthCheckTimeout: cluster?.healthCheckTimeout ?? 3,
    healthCheckHealthy: cluster?.healthCheckHealthy ?? 2,
    healthCheckUnhealthy: cluster?.healthCheckUnhealthy ?? 3,
    passiveHealthCheckEnabled: cluster?.passiveHealthCheckEnabled ?? false,
    passiveHealthyHttpStatuses: (cluster?.passiveHealthyHttpStatuses ?? []).join(", "),
    passiveUnhealthyHttpStatuses: (cluster?.passiveUnhealthyHttpStatuses ?? []).join(", "),
    passiveHealthySuccesses: cluster?.passiveHealthySuccesses ?? 0,
    passiveUnhealthyHttpFailures: cluster?.passiveUnhealthyHttpFailures ?? 0,
    passiveUnhealthyTcpFailures: cluster?.passiveUnhealthyTcpFailures ?? 0,
    passiveUnhealthyTimeouts: cluster?.passiveUnhealthyTimeouts ?? 0,
    keepalivePoolSize: cluster?.keepalivePoolSize ?? 320,
    keepalivePoolIdleTimeout: cluster?.keepalivePoolIdleTimeout ?? 60,
    keepalivePoolRequests: cluster?.keepalivePoolRequests ?? 1000,
    warmUpEnabled: cluster?.warmUpEnabled ?? false,
    warmUpSeconds: cluster?.warmUpSeconds ?? 30,
    warmUpMinWeightPercent: cluster?.warmUpMinWeightPercent ?? 10,
    tlsVerify: cluster?.tlsVerify === null || cluster?.tlsVerify === undefined
      ? ""
      : cluster.tlsVerify
        ? "true"
        : "false",
    tlsClientCertBindingId: cluster?.tlsClientCertBindingId ?? "",
    tlsCaCerts: "",
    clearTlsCa: false,
  };
}

function statusList(text: string): number[] {
  return text
    .split(/[\s,]+/)
    .map((item) => item.trim())
    .filter(Boolean)
    .map(Number)
    .filter((value) => Number.isFinite(value));
}

export function buildClusterPayload(state: UpstreamFormState): ClusterPayload {
  return {
    name: state.name.trim(),
    description: state.description.trim() || null,
    scheme: state.scheme,
    lbType: state.lbType,
    hashOn: state.lbType === "chash" ? state.hashOn : null,
    hashKey: state.lbType === "chash" && state.hashOn !== "consumer"
      ? state.hashKey.trim() || null
      : null,
    passHost: state.passHost,
    upstreamHost: state.passHost === "rewrite" ? state.upstreamHost.trim() || null : null,
    connectTimeout: state.connectTimeout,
    sendTimeout: state.sendTimeout,
    readTimeout: state.readTimeout,
    retries: state.retries,
    retryTimeout: state.retryTimeout.trim() === "" ? null : Number(state.retryTimeout),
    healthCheckEnabled: state.healthCheckEnabled,
    healthCheckType: state.healthCheckType,
    healthCheckPath: state.healthCheckPath.trim() || "/",
    healthCheckInterval: state.healthCheckInterval,
    healthCheckTimeout: state.healthCheckTimeout,
    healthCheckHealthy: state.healthCheckHealthy,
    healthCheckUnhealthy: state.healthCheckUnhealthy,
    passiveHealthCheckEnabled: state.passiveHealthCheckEnabled,
    passiveHealthyHttpStatuses: statusList(state.passiveHealthyHttpStatuses),
    passiveUnhealthyHttpStatuses: statusList(state.passiveUnhealthyHttpStatuses),
    passiveHealthySuccesses: state.passiveHealthySuccesses,
    passiveUnhealthyHttpFailures: state.passiveUnhealthyHttpFailures,
    passiveUnhealthyTcpFailures: state.passiveUnhealthyTcpFailures,
    passiveUnhealthyTimeouts: state.passiveUnhealthyTimeouts,
    keepalivePoolSize: state.keepalivePoolSize,
    keepalivePoolIdleTimeout: state.keepalivePoolIdleTimeout,
    keepalivePoolRequests: state.keepalivePoolRequests,
    warmUpEnabled: state.warmUpEnabled,
    warmUpSeconds: state.warmUpSeconds,
    warmUpMinWeightPercent: state.warmUpMinWeightPercent,
    tlsVerify: state.tlsVerify === "" ? null : state.tlsVerify === "true",
    tlsClientCertBindingId: state.tlsClientCertBindingId || null,
    tlsCaCerts: state.clearTlsCa ? null : state.tlsCaCerts.trim() || null,
  };
}

export function isUpstreamFormInvalid(
  state: UpstreamFormState,
  hasExistingCa = false,
): boolean {
  if (!state.name.trim()) {
    return true;
  }

  if (state.lbType === "chash") {
    if (!state.hashOn) {
      return true;
    }

    if (state.hashOn !== "consumer" && !state.hashKey.trim()) {
      return true;
    }
  }

  if (state.passHost === "rewrite") {
    const host = state.upstreamHost.trim();
    if (!host || host.includes("://") || host.includes("/")) {
      return true;
    }
  }

  if (state.passiveHealthCheckEnabled && !state.healthCheckEnabled) {
    return true;
  }

  if (state.warmUpEnabled && state.lbType !== "roundrobin") {
    return true;
  }

  if (
    (state.healthCheckType === "http" || state.healthCheckType === "https")
    && !state.healthCheckPath.trim().startsWith("/")
  ) {
    return true;
  }

  if (hasExistingCa && !state.clearTlsCa && state.tlsCaCerts.trim().length === 0) {
    return true;
  }

  return !numericRangeInvalid(state);
}

function within(value: number, min: number, max: number): boolean {
  return Number.isFinite(value) && value >= min && value <= max;
}

function numericRangeInvalid(state: UpstreamFormState): boolean {
  if (
    !within(state.connectTimeout, 0.001, 999.999)
    || !within(state.sendTimeout, 0.001, 999.999)
    || !within(state.readTimeout, 0.001, 999.999)
    || !within(state.retries, 0, 5)
    || (state.retryTimeout.trim() !== ""
      && !within(Number(state.retryTimeout), 0, 999.999))
  ) {
    return true;
  }

  if (
    !within(state.healthCheckInterval, 1, 3600)
    || !within(state.healthCheckTimeout, 1, 3600)
    || !within(state.healthCheckHealthy, 1, 254)
    || !within(state.healthCheckUnhealthy, 1, 254)
  ) {
    return true;
  }

  if (
    !within(state.passiveHealthySuccesses, 0, 254)
    || !within(state.passiveUnhealthyHttpFailures, 0, 254)
    || !within(state.passiveUnhealthyTcpFailures, 0, 254)
    || !within(state.passiveUnhealthyTimeouts, 0, 254)
  ) {
    return true;
  }

  if (
    !within(state.keepalivePoolSize, 1, 10000)
    || !within(state.keepalivePoolIdleTimeout, 0, 3600)
    || !within(state.keepalivePoolRequests, 1, 1000000)
  ) {
    return true;
  }

  if (!within(state.warmUpSeconds, 1, 3600) || !within(state.warmUpMinWeightPercent, 1, 100)) {
    return true;
  }

  return statusList(state.passiveHealthyHttpStatuses).some((status) => status < 200 || status > 599)
    || statusList(state.passiveUnhealthyHttpStatuses).some(
      (status) => status < 200 || status > 599,
    );
}
