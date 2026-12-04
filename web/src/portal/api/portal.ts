import { request } from "@/shared/api/http";
import type {
  AuthorizationRequestDetails,
  ConsentDecisionResponse,
  DeviceActivationDetails,
  DeviceDecisionResponse,
} from "@/shared/api/types";

export const portalApi = {
  consent: (requestId: string) =>
    request<AuthorizationRequestDetails>(`/api/oidc/authorization-requests/${requestId}`),

  decideConsent: (requestId: string, approve: boolean, allowOfflineAccess: boolean) =>
    request<ConsentDecisionResponse>(
      `/api/oidc/authorization-requests/${requestId}/decision`,
      { method: "POST", body: JSON.stringify({ approve, allowOfflineAccess }) },
    ),

  device: (userCode: string) =>
    request<DeviceActivationDetails>(
      `/api/oidc/device?user_code=${encodeURIComponent(userCode.trim())}`,
    ),

  decideDevice: (userCode: string, approve: boolean, allowOfflineAccess: boolean) =>
    request<DeviceDecisionResponse>("/api/oidc/device/decision", {
      method: "POST",
      body: JSON.stringify({ userCode, approve, allowOfflineAccess }),
    }),
};
