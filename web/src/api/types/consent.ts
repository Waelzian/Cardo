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

export interface ConsentDecisionRequest {
  approve: boolean;
  allowOfflineAccess: boolean;
}

export interface ConsentDecisionResponse {
  redirectUrl: string;
}
