export interface AppPackageSummary {
  id: string;
  slug: string;
  name: string;
  description: string | null;
  iconUrl: string | null;
  source: "builtin" | "uploaded";
  system: boolean;
  currentVersion: string | null;
  versionCount: number;
  deploymentCount: number;
  updatedAt: string;
}

export interface AppPackageVersionSummary {
  id: string;
  version: string;
  sha256: string;
  signature: string;
  releaseNotes: string | null;
  publishedByName: string | null;
  publishedAt: string;
}

export interface AppPackageDetail {
  summary: AppPackageSummary;
  manifest: string;
  versions: AppPackageVersionSummary[];
}

export interface AppPackageVersionDetail {
  id: string;
  version: string;
  manifest: string;
  sha256: string;
  releaseNotes: string | null;
  publishedAt: string;
}

export interface AppPackageListResponse {
  items: AppPackageSummary[];
  total: number;
}

export interface AppStoreSummary {
  total: number;
  system: number;
  deployments: number;
}

export interface ComposeImportResult {
  manifest: string | null;
  warnings: string[];
  errors: string[];
}

export interface AppPlacementNode {
  id: string;
  name: string;
  online: boolean;
  maintenanceMode: boolean;
  os: string | null;
  arch: string | null;
  cpuCores: number;
  memoryBytes: number;
  dockerAvailable: boolean;
  dockerVersion: string | null;
  appDeployCapable: boolean;
  processDeployCapable?: boolean;
  tags: string[];
  deploymentCount: number;
  eligible: boolean;
  reasons: string[];
}

export interface AppPlacementResponse {
  items: AppPlacementNode[];
}
