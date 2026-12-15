export interface GatewayConsumer {
  id: string;
  deploymentId: string;
  username: string;
  displayName: string;
  enabled: boolean;
  consumerGroupId: string | null;
  consumerGroupName: string | null;
  credentialCount: number;
  bindingCount: number;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface ConsumerCredential {
  id: string;
  consumerId: string;
  type: string;
  name: string | null;
  identifier: string | null;
  secretPrefix: string;
  config: Record<string, unknown>;
  expiresAt: string | null;
  revokedAt: string | null;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface CreatedConsumerCredential {
  credential: ConsumerCredential;
  secrets: Record<string, string>;
}

export interface CredentialType {
  type: string;
  displayName: string;
  schema: string;
  secretFields: string[];
  identityField: string | null;
}

export interface GatewayConsumerGroup {
  id: string;
  deploymentId: string;
  name: string;
  description: string | null;
  plugins: Record<string, unknown>;
  enabled: boolean;
  consumerCount: number;
  bindingCount: number;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface GatewayResourceOption {
  identifier: string;
  displayName: string;
  enabled: boolean;
  scopes: string[];
}
