export interface AlertRule {
  id: string;
  name: string;
  metric: string;
  comparator: string;
  threshold: number;
  durationSeconds: number;
  scopeMode: string;
  scopeValue: string | null;
  emailEnabled: boolean;
  emailRecipients: string | null;
  webhookEnabled: boolean;
  webhookUrl: string | null;
  silenceMinutes: number;
  enabled: boolean;
  createdByUserId: string | null;
  createdByName: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AlertRulePayload {
  name: string;
  metric: string;
  comparator: string;
  threshold: number;
  durationSeconds: number;
  scopeMode: string;
  scopeValue: string | null;
  emailEnabled: boolean;
  emailRecipients: string | null;
  webhookEnabled: boolean;
  webhookUrl: string | null;
  silenceMinutes: number;
  enabled: boolean;
}

export interface AlertEvent {
  id: string;
  ruleId: string;
  ruleName: string;
  serverId: string;
  serverName: string;
  metric: string;
  comparator: string;
  threshold: number;
  observedValue: number;
  state: string;
  startedAt: string;
  lastEvaluatedAt: string;
  resolvedAt: string | null;
  lastNotifiedAt: string | null;
  notifyError: string | null;
}

export interface AlertEventListResponse {
  items: AlertEvent[];
  nextCursor: string | null;
}
