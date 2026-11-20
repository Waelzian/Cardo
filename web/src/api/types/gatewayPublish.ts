import type { GatewayApply } from './gateway';

export type GatewayPublishRecordStatus = 'adopted' | 'published' | 'blocked';

export type GatewayPublishRecordSource = 'adopt' | 'publish' | 'rollback';

/** 列表/详情的派生状态：当前版本取运行面状态，历史版本为已被取代。 */
export type GatewayPublishDerivedStatus = GatewayApplyStatus | 'superseded';

type GatewayApplyStatus = GatewayApply['status'];

export interface GatewayPublishRecordSummary {
  id: string;
  status: GatewayPublishRecordStatus;
  source: GatewayPublishRecordSource;
  version: number | null;
  previousVersion: number | null;
  changeCount: number;
  note: string | null;
  createdAt: string;
  createdByName: string | null;
  appliedAt: string | null;
  isCurrent: boolean;
  derivedStatus: GatewayPublishDerivedStatus | null;
}

export interface GatewayPublishListItem {
  record: GatewayPublishRecordSummary;
  isCurrent: boolean;
  derivedStatus: GatewayPublishDerivedStatus | null;
}

export interface GatewayPublishDetail {
  id: string;
  status: GatewayPublishRecordStatus;
  source: GatewayPublishRecordSource;
  version: number | null;
  previousVersion: number | null;
  snapshotId: string | null;
  changeCount: number;
  note: string | null;
  createdAt: string;
  createdByName: string | null;
  appliedAt: string | null;
  isCurrent: boolean;
  derivedStatus: GatewayPublishDerivedStatus | null;
  diff: GatewayDiffEnvelope | null;
  validation: { blocking: GatewayValidationIssue[]; warnings: GatewayValidationIssue[] } | null;
  baseline: GatewayBaselineView | null;
}

export interface GatewayPublishResponse {
  record: GatewayPublishRecordSummary;
  apply: GatewayApply;
}

export interface GatewayPublishRequest {
  note?: string | null;
}

export interface GatewayDiffEnvelope {
  changes: GatewayChangeEntry[];
  affected: GatewayAffectedEntry[];
}

export interface GatewayChangeEntry {
  kind: 'application' | 'route' | 'cluster' | 'destination';
  id: string;
  name: string;
  displayName: string;
  operation: 'added' | 'updated' | 'removed';
  fields: GatewayFieldChange[];
  runtimeImpact: boolean;
  runtimeImpactReason: string | null;
}

export interface GatewayFieldChange {
  field: string;
  label: string;
  oldValue: string | null;
  newValue: string | null;
}

export interface GatewayAffectedEntry {
  kind: string;
  id: string;
  name: string;
  displayName: string;
  applicationName: string;
  reason: string;
}

export interface GatewayValidationIssue {
  kind: string;
  id: string | null;
  name: string | null;
  message: string;
  hint: string;
}

export interface GatewayChangesetResponse {
  baselineVersion: number | null;
  pointerVersion: number;
  hasBaseline: boolean;
  payloadUnchanged: boolean;
  lastRollbackFromVersion: string | null;
  lastRollbackToVersion: string | null;
  changes: GatewayChangeEntry[];
  affected: GatewayAffectedEntry[];
  validation: { blocking: GatewayValidationIssue[]; warnings: GatewayValidationIssue[] };
}

export interface GatewayBaselineView {
  applications: Array<{
    id: string;
    name: string;
    displayName: string;
    description: string | null;
    enabled: boolean;
  }>;
  routes: Array<{
    id: string;
    applicationId: string;
    name: string;
    displayName: string;
    clusterId: string;
    protection: string;
    resourceIdentifier: string | null;
    requiredScopes: string[];
    hosts: string[];
    pathPrefix: string | null;
    pathPattern: string | null;
    methods: string[];
    order: number;
    enabled: boolean;
  }>;
  clusters: Array<{
    id: string;
    name: string;
    displayName: string;
    description: string | null;
    enabled: boolean;
  }>;
  destinations: Array<{
    id: string;
    clusterId: string;
    name: string;
    address: string;
    host: string | null;
    enabled: boolean;
  }>;
}
