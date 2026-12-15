export type NativeResourceKind = "service" | "plugin_config" | "proto";

export interface NativeResourceDependency {
  kind: string;
  resourceId: string;
}

export interface NativeResource {
  kind: NativeResourceKind;
  resourceId: string;
  enabled: boolean;
  source: "manual" | "imported";
  body: unknown;
  secretFields: string[];
  dependencies: NativeResourceDependency[];
  createdAt: string;
  updatedAt: string;
  createdBy: string | null;
  version: string | null;
}

export interface NativeResourceList {
  deploymentId: string;
  enabled: boolean;
  patchCount: number;
  items: NativeResource[];
}

export interface NativeResourceWriteResult {
  resource: NativeResource;
  warnings: string[];
  schemaValidated: boolean;
}

export interface NativeResourceSettings {
  enabled: boolean;
  resourceCount: number;
  patchCount: number;
}

export interface ResourcePatchInfo {
  kind: string;
  resourceId: string;
  patch: unknown;
  updatedAt: string | null;
  updatedBy: string | null;
  version: string | null;
}

export interface SaveResourcePatchResult {
  patch: ResourcePatchInfo;
  warnings: string[];
  schemaValidated: boolean;
}
