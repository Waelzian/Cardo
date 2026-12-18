import { commonEn } from "./base/common.en";
import { authEn } from "./base/auth.en";
import { accountEn } from "./base/account.en";
import { identityEn } from "./base/identity.en";
import { settingsEn } from "./base/settings.en";
import { workspacesEn } from "./base/workspaces.en";
import { alertChannelsEn } from "./base/alertChannels.en";
import { overviewEn } from "./base/overview.en";
import { setupEn } from "./base/setup.en";
import { permissionsEn } from "./base/permissions.en";
import { serversCoreEn } from "./base/serversCore.en";
import { serversMonitoringEn } from "./base/serversMonitoring.en";
import { serversFilesEn } from "./base/serversFiles.en";
import { serversOpsEn } from "./base/serversOps.en";
import { alertsEn } from "./base/alerts.en";
import { serversOpsSessionsEn } from "./base/serversOpsSessions.en";
import { serversSecurityEn } from "./base/serversSecurity.en";
import { panelEn } from "./base/panel.en";
import { serversProcessesEn } from "./base/serversProcesses.en";
import { serversTemplatesEn } from "./base/serversTemplates.en";
import { gatewayEn } from "./gateway";
import { certificatesEn } from "./certificates";
import { appsEn } from "./apps";
import { containersEn } from "./containers";
import { observabilityEn } from "./observability";
import { realtimeEn } from "./realtime";
import { liveObserveEn } from "./liveObserve";
import { trafficEn } from "./traffic";
import { navigationEn } from "./navigation";
import type { zh } from "./zh";

type Dictionary = Record<keyof typeof zh, string>;

export const en: Dictionary = {
  ...commonEn,
  ...authEn,
  ...accountEn,
  ...identityEn,
  ...settingsEn,
  ...workspacesEn,
  ...alertChannelsEn,
  ...overviewEn,
  ...setupEn,
  ...permissionsEn,
  ...serversCoreEn,
  ...serversMonitoringEn,
  ...serversFilesEn,
  ...serversOpsEn,
  ...alertsEn,
  ...serversOpsSessionsEn,
  ...serversSecurityEn,
  ...panelEn,
  ...serversProcessesEn,
  ...serversTemplatesEn,
  ...navigationEn,
  ...gatewayEn,
  ...certificatesEn,
  ...appsEn,
  ...containersEn,
  ...observabilityEn,
  ...realtimeEn,
  ...liveObserveEn,
  ...trafficEn,
};
