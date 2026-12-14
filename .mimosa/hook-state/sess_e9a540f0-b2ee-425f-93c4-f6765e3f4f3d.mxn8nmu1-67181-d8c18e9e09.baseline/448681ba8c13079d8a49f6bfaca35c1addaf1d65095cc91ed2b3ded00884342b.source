export interface ConsentScope {
  name: string;
  displayName: string;
  description: string | null;
  isOfflineAccess: boolean;
  alreadyGranted: boolean;
}

export interface AuthorizationRequestDetails {
  requestId: string;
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

export interface ConsentDecisionResponse {
  redirectUrl: string;
}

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

export interface DeviceDecisionResponse {
  status: "approved" | "denied";
}
