import { request } from './http';
import type {
  AuthorizationRequestDetails,
  ConsentDecisionRequest,
  ConsentDecisionResponse,
} from './types';

export const consentApi = {
  get: (requestId: string) =>
    request<AuthorizationRequestDetails>(`/api/oidc/authorization-requests/${requestId}`),

  decide: (requestId: string, payload: ConsentDecisionRequest) =>
    request<ConsentDecisionResponse>(`/api/oidc/authorization-requests/${requestId}/decision`, {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
};
