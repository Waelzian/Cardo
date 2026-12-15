export interface CapabilityProfile {
  deploymentId: string;
  apisixVersion: string | null;
  httpPlugins: string[];
  streamPlugins: string[];
  streamSupported: boolean | null;
  controlApiSupported: boolean | null;
  cardoAuthPresent: boolean | null;
  cardoAuthVersion: string | null;
  catalogHash: string | null;
  warnings: string[];
  probedAt: string;
  verdict: "compatible" | "warning" | "blocking";
}

export interface UpgradeCheck {
  storedVersion: string | null;
  liveVersion: string | null;
  versionChanged: boolean;
  addedHttpPlugins: string[];
  removedHttpPlugins: string[];
  addedStreamPlugins: string[];
  removedStreamPlugins: string[];
  streamSupportedChanged: boolean;
  catalogHashChanged: boolean;
  verdict: "compatible" | "warning" | "blocking";
  warnings: string[];
  checkedAt: string;
}

export interface RestoreCounts {
  applications: number;
  routes: number;
  clusters: number;
  destinations: number;
  certificates: number;
  consumers: number;
  consumerGroups: number;
  credentials: number;
  globalPlugins: number;
  pluginMetadata: number;
  nativeResources: number;
  patches: number;
}

export interface RestorePreview {
  canRestore: boolean;
  counts: RestoreCounts;
  conflicts: string[];
  warnings: string[];
}

export interface RestoreResult {
  deploymentId: string;
  counts: RestoreCounts;
  warnings: string[];
}
