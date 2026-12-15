export interface PluginPackVersionSummary {
  id: string;
  version: string;
  status: string;
  signatureStatus: string;
  hasArchive: boolean;
  uploadedAt: string;
  approvedAt: string | null;
}

export interface PluginPack {
  id: string;
  name: string;
  displayName: string;
  packageVersion: string;
  category: string | null;
  description: string | null;
  schema: string;
  metadataSchema: string | null;
  uiSchema: string | null;
  positions: string[];
  encryptFields: string[];
  versionRange: string | null;
  docsUrl: string | null;
  source: string;
  status: string;
  createdAt: string;
  updatedAt: string;
  version: string | null;
  currentVersionId: string | null;
  signatureStatus: string | null;
  hasArchive: boolean;
  versions: PluginPackVersionSummary[];
}

export interface PluginPackVersion {
  id: string;
  packId: string;
  name: string;
  displayName: string;
  version: string;
  status: string;
  signatureStatus: string;
  signingKeyId: string | null;
  archiveSha256: string | null;
  archiveSize: number | null;
  hasArchive: boolean;
  manifest: string;
  uploadedAt: string;
  approvedAt: string | null;
  warnings: string[];
}

export interface PluginSigningKey {
  id: string;
  keyId: string;
  name: string;
  algorithm: string;
  publicKey: string;
  enabled: boolean;
  createdAt: string;
  disabledAt: string | null;
}

export interface PluginInstallationAgentStatus {
  agentId: string;
  name: string;
  status: string;
  error: string | null;
  instanceId: string | null;
  instanceName: string | null;
}

export interface PluginInstallationSkippedTarget {
  instanceId: string | null;
  name: string;
  reasonCode: string;
}

export interface PluginInstallation {
  id: string;
  deploymentId: string;
  pluginName: string;
  packId: string;
  versionId: string | null;
  version: string | null;
  previousVersionId: string | null;
  operation: string;
  status: string;
  requestedAt: string;
  finishedAt: string | null;
  error: string | null;
  note: string | null;
  agents: PluginInstallationAgentStatus[];
  skipped: PluginInstallationSkippedTarget[];
}

export interface PluginInstallationStep {
  id: string;
  agentId: string | null;
  instanceId: string | null;
  commandId: string | null;
  stage: string;
  status: string;
  startedAt: string | null;
  finishedAt: string | null;
  detail: string | null;
  error: string | null;
}

export interface PluginPackList {
  items: PluginPack[];
}
