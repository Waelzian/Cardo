import { UserManager, WebStorageStateStore } from 'oidc-client-ts';

export const userManager = new UserManager({
  authority: 'http://localhost:5080',
  client_id: 'demo-spa',
  redirect_uri: 'http://127.0.0.1:5174/callback',
  post_logout_redirect_uri: 'http://127.0.0.1:5174/',
  response_type: 'code',
  response_mode: 'query',
  scope: 'openid profile email offline_access',
  loadUserInfo: true,
  automaticSilentRenew: false,
  monitorSession: false,
  userStore: new WebStorageStateStore({ store: window.sessionStorage }),
});
