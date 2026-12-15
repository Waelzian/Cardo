import type { CredentialType } from "./consumers";

export interface PluginField {
  name: string;
  type: string;
  required: boolean;
  description: string | null;
  enumValues: string[] | null;
  min: number | null;
  max: number | null;
  default: unknown;
  dependsOn: string | null;
  dependsOnValues: string[] | null;
}

export interface PluginDefinition {
  name: string;
  displayName: string;
  description: string;
  fields: PluginField[];
  positions: string[];
  requiresConsumer: boolean;
  requiresApiKeyAuth: boolean;
  requiredUpstreamScheme: string | null;
  hasMetadataSchema: boolean;
  formMode: string;
  secretFields: string[];
  available: boolean;
  trusted: boolean;
  warning: string | null;
  source: string;
  overridden: boolean;
  authPlane?: string | null;
  generatedBy?: string | null;
  requiresCredentialType?: string | null;
}

export interface PluginCatalog {
  plugins: PluginDefinition[];
}

export interface SchemaPlugin {
  name: string;
  positions: string[];
  hasMetadataSchema: boolean;
  isStream: boolean;
  requiresConsumer: boolean;
  requiresApiKeyAuth: boolean;
  requiredUpstreamScheme: string | null;
  secretFields: string[];
  available: boolean;
  trusted: boolean;
  warning: string | null;
  source: string;
  overridden: boolean;
  authPlane?: string | null;
  generatedBy?: string | null;
  requiresCredentialType?: string | null;
}

export interface AuthPluginCoverage {
  name: string;
  coveredBy: string;
}

export interface DeploymentPluginCatalog {
  deploymentId: string;
  apisixVersion: string | null;
  catalogHash: string | null;
  updatedAt: string | null;
  httpPluginCount: number;
  streamPluginCount: number;
  typed: PluginDefinition[];
  schemaDriven: SchemaPlugin[];
  streamPlugins: string[];
  rejected: string[];
  identityCovered: AuthPluginCoverage[];
  credentialTypes: CredentialType[];
}

export interface PluginSchema {
  name: string;
  schema: string;
}

export interface GlobalPlugins {
  deploymentId: string;
  plugins: Record<string, unknown>;
  updatedAt: string;
  version: string | null;
}

export interface PluginMetadataItem {
  plugin: string;
  displayName: string;
  schema: string;
  values: Record<string, unknown> | null;
  updatedAt: string | null;
  version: string | null;
}

export interface PluginMetadataList {
  deploymentId: string;
  probedAt: string | null;
  items: PluginMetadataItem[];
}

export interface PluginOverride {
  pluginName: string;
  enabled: boolean;
  displayName: string | null;
  category: string | null;
  positions: string[] | null;
  uiSchema: string | null;
  encryptFields: string[];
  trusted: boolean;
  notes: string | null;
  updatedAt: string;
  version: string | null;
}

export interface PluginOverrideList {
  deploymentId: string;
  items: PluginOverride[];
}

export interface UnsafePluginRequestInfo {
  id: string;
  status: string;
  requestedBy: string;
  requestedByName: string;
  requestedAt: string;
  approvedBy: string | null;
  approvedByName: string | null;
  approvedAt: string | null;
  note: string | null;
}

export interface UnsafePluginStatus {
  deploymentId: string;
  enabled: boolean;
  requests: UnsafePluginRequestInfo[];
}
