export interface CertificateMaterial {
  cert: string;
  keyFingerprint: string;
}

export interface CertificateBindingSummary {
  bindingId: string;
  targetId: string;
  targetName: string;
  usage: string;
  status: string;
  materialVersion: number;
  appliedMaterialVersion: number;
  lastError: string | null;
  updatedAt: string;
}

export interface Certificate {
  id: string;
  name: string;
  source: string;
  status: string;
  materialVersion: number;
  materials: CertificateMaterial[];
  acmeIssuerId: string | null;
  acmeDomains: string[];
  autoRenew: boolean;
  notBefore: string | null;
  expiresAt: string | null;
  lastIssuedAt: string | null;
  lastAttemptAt: string | null;
  renewalFailures: number;
  renewalLeadDays: number | null;
  renewalDueAt: string | null;
  issuanceStage: string | null;
  issuanceOrderStatus: string | null;
  lastError: string | null;
  createdAt: string;
  updatedAt: string;
  version: string | null;
  bindings: CertificateBindingSummary[];
}

export interface CertificateSummary {
  total: number;
  attention: number;
  expiring: number;
  expired: number;
  failed: number;
  issuing: number;
  bindings: number;
  bindingFailed: number;
  bindingBlocked: number;
}

export interface CertificatePayload {
  name: string;
  source?: string | null;
  pairs?: { cert: string; key: string }[] | null;
  acmeIssuerId?: string | null;
  acmeDomains?: string[] | null;
  autoRenew: boolean;
}

export interface UpdateCertificatePayload {
  certificate: CertificatePayload;
  version: string;
}

export interface CertificateIssuer {
  id: string;
  name: string;
  provider: string;
  acmeDirectory: string;
  accountEmail: string;
  renewalLeadDays: number;
  enabled: boolean;
  hasCredentials: boolean;
  certificateCount: number;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface CertificateIssuerPayload {
  name: string;
  provider: string;
  acmeDirectory: string;
  accountEmail: string;
  renewalLeadDays: number;
  enabled: boolean;
  providerCredentials?: Record<string, unknown> | null;
}

export interface CertificateIssuerTestResult {
  ok: boolean;
  message: string;
}

export interface GatewayCertificateBinding {
  id: string;
  deploymentId: string;
  certificateId: string;
  certificateName: string;
  certificateSource: string;
  certificateStatus: string;
  certificateExpiresAt: string | null;
  name: string;
  usage: string;
  snis: string[];
  sslProtocols: string[];
  hasClientCa: boolean;
  clientDepth: number;
  materialVersion: number;
  appliedMaterialVersion: number;
  status: string;
  syncReleaseId: string | null;
  lastError: string | null;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface GatewayCertificateBindingPayload {
  certificateId: string;
  name?: string | null;
  usage: string;
  snis?: string[] | null;
  sslProtocols?: string[] | null;
  clientCa?: string | null;
  clientDepth?: number | null;
  clearClientCa?: boolean;
}

export interface UpdateGatewayCertificateBindingPayload {
  binding: GatewayCertificateBindingPayload;
  version: string;
}

export interface CertificateBindingSummaryResponse {
  total: number;
  server: number;
  client: number;
  pending: number;
  syncing: number;
  applied: number;
  failed: number;
  blocked: number;
}

export interface CertificateBindingUsageReference {
  id: string;
  name: string;
  applicationName: string | null;
  matchedHosts: string[];
}

export interface CertificateBindingUsage {
  bindingId: string;
  issuanceInProgress: boolean;
  renewalScheduled: boolean;
  upstreams: CertificateBindingUsageReference[];
  routes: CertificateBindingUsageReference[];
  uncoveredSnis: string[];
  blockers: string[];
  warnings: string[];
}
