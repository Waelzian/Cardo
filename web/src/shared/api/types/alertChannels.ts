export type AlertChannelKind = "feishu" | "dingtalk" | "wecom" | "slack" | "webhook";

export type AlertChannelSeverity = "info" | "warning" | "critical";

export type AlertChannel = {
  id: string;
  name: string;
  kind: AlertChannelKind;
  enabled: boolean;
  minSeverity: AlertChannelSeverity;
  notifyOnResolved: boolean;
  urlHint: string;
  hasSecret: boolean;
  lastTestedAt: string | null;
  lastTestOk: boolean | null;
  lastTestError: string | null;
  createdAt: string;
  updatedAt: string;
};

export type CreateAlertChannelPayload = {
  name: string;
  kind: AlertChannelKind;
  enabled: boolean;
  minSeverity: AlertChannelSeverity;
  notifyOnResolved: boolean;
  url: string;
  secret?: string | null;
};

export type UpdateAlertChannelPayload = {
  name: string;
  kind: AlertChannelKind;
  enabled: boolean;
  minSeverity: AlertChannelSeverity;
  notifyOnResolved: boolean;
  url?: string | null;
  secret?: string | null;
  clearSecret?: boolean;
};

export type TestAlertChannelResult = {
  success: boolean;
  error: string | null;
  testedAt: string;
};
