import type { ConsentScope } from './consent';

export interface DeviceActivationDetails {
  userCode: string;
  clientId: string;
  clientName: string;
  clientDescription: string | null;
  resourceIdentifier: string | null;
  resourceDisplayName: string | null;
  preauthorized: boolean;
  offlineAccessRequested: boolean;
  offlineAccessGranted: boolean;
  scopes: ConsentScope[];
}

export interface DeviceDecisionRequest {
  userCode: string;
  approve: boolean;
  allowOfflineAccess: boolean;
}

export interface DeviceDecisionResponse {
  status: 'approved' | 'denied';
}
