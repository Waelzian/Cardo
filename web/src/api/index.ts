import { accountApi } from './account';
import { authApi } from './auth';
import { clientsApi } from './clients';
import { consentApi } from './consent';
import { deviceApi } from './device';
import { gatewayApi } from './gateway';
import { gatewayPublishApi } from './gatewayPublish';
import { platformApi } from './platform';
import { resourcesApi } from './resources';
import { rolesApi } from './roles';
import { oidcSettingsApi, signingKeysApi } from './signingKeys';
import { setupApi } from './setup';
import { groupsApi, usersApi } from './users';

export { ApiError } from './http';
export type { UserListQuery } from './users';
export type { ClientListQuery } from './clients';

export const api = {
  ...setupApi,
  ...authApi,
  ...platformApi,
  users: usersApi,
  groups: groupsApi,
  clients: clientsApi,
  resources: resourcesApi,
  roles: rolesApi,
  signingKeys: signingKeysApi,
  oidcSettings: oidcSettingsApi,
  consent: consentApi,
  device: deviceApi,
  gateway: gatewayApi,
  gatewayPublish: gatewayPublishApi,
  account: accountApi,
};
