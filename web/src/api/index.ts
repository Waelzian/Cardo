import { accountApi } from './account';
import { authApi } from './auth';
import { platformApi } from './platform';
import { setupApi } from './setup';
import { groupsApi, usersApi } from './users';

export { ApiError } from './http';
export type { UserListQuery } from './users';

export const api = {
  ...setupApi,
  ...authApi,
  ...platformApi,
  users: usersApi,
  groups: groupsApi,
  account: accountApi,
};
