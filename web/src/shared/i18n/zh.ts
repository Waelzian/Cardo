import { commonZh } from "./base/common.zh";
import { authZh } from "./base/auth.zh";
import { accountZh } from "./base/account.zh";
import { identityZh } from "./base/identity.zh";
import { settingsZh } from "./base/settings.zh";
import { workspacesZh } from "./base/workspaces.zh";
import { alertChannelsZh } from "./base/alertChannels.zh";
import { overviewZh } from "./base/overview.zh";
import { setupZh } from "./base/setup.zh";
import { permissionsZh } from "./base/permissions.zh";
import { serversCoreZh } from "./base/serversCore.zh";
import { serversMonitoringZh } from "./base/serversMonitoring.zh";
import { serversFilesZh } from "./base/serversFiles.zh";
import { serversOpsZh } from "./base/serversOps.zh";
import { alertsZh } from "./base/alerts.zh";
import { serversOpsSessionsZh } from "./base/serversOpsSessions.zh";
import { serversSecurityZh } from "./base/serversSecurity.zh";
import { panelZh } from "./base/panel.zh";
import { serversProcessesZh } from "./base/serversProcesses.zh";
import { serversTemplatesZh } from "./base/serversTemplates.zh";
import { gatewayZh } from "./gateway";
import { certificatesZh } from "./certificates";
import { appsZh } from "./apps";
import { containersZh } from "./containers";
import { observabilityZh } from "./observability";
import { realtimeZh } from "./realtime";
import { liveObserveZh } from "./liveObserve";
import { trafficZh } from "./traffic";
import { navigationZh } from "./navigation";

export const zh = {
  ...commonZh,
  ...authZh,
  ...accountZh,
  ...identityZh,
  ...settingsZh,
  ...workspacesZh,
  ...alertChannelsZh,
  ...overviewZh,
  ...setupZh,
  ...permissionsZh,
  ...serversCoreZh,
  ...serversMonitoringZh,
  ...serversFilesZh,
  ...serversOpsZh,
  ...alertsZh,
  ...serversOpsSessionsZh,
  ...serversSecurityZh,
  ...panelZh,
  ...serversProcessesZh,
  ...serversTemplatesZh,
  ...navigationZh,
  ...gatewayZh,
  ...certificatesZh,
  ...appsZh,
  ...containersZh,
  ...observabilityZh,
  ...realtimeZh,
  ...liveObserveZh,
  ...trafficZh,
} as const;
