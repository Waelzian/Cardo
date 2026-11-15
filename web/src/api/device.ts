import { request } from './http';
import type {
  DeviceActivationDetails,
  DeviceDecisionRequest,
  DeviceDecisionResponse,
} from './types';

export const deviceApi = {
  get: (userCode: string) =>
    request<DeviceActivationDetails>(`/api/oidc/device?user_code=${encodeURIComponent(userCode)}`),

  decide: (payload: DeviceDecisionRequest) =>
    request<DeviceDecisionResponse>('/api/oidc/device/decision', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
};
