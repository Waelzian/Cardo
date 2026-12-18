export type IssuerCredentialState = {
  apiToken: string;
  accessKeyId: string;
  accessKeySecret: string;
  secretId: string;
  secretKey: string;
  region: string;
  endpoint: string;
  token: string;
  deploymentId: string;
  deploymentTouched: boolean;
};

export function emptyIssuerCredentials(): IssuerCredentialState {
  return {
    apiToken: "",
    accessKeyId: "",
    accessKeySecret: "",
    secretId: "",
    secretKey: "",
    region: "",
    endpoint: "",
    token: "",
    deploymentId: "",
    deploymentTouched: false,
  };
}

export function hasCredentialInput(state: IssuerCredentialState): boolean {
  return Boolean(
    state.apiToken.trim()
    || state.accessKeyId.trim()
    || state.accessKeySecret.trim()
    || state.secretId.trim()
    || state.secretKey.trim()
    || state.region.trim()
    || state.endpoint.trim()
    || state.token.trim()
    || state.deploymentId.trim()
    || state.deploymentTouched,
  );
}

export function buildProviderCredentials(
  provider: string,
  state: IssuerCredentialState,
): Record<string, string> | null {
  if (provider === "http01") {
    if (!state.deploymentTouched && !state.deploymentId.trim()) {
      return null;
    }

    return state.deploymentId.trim()
      ? { deploymentId: state.deploymentId.trim() }
      : {};
  }

  if (!hasCredentialInput(state)) {
    return null;
  }

  const result: Record<string, string> = {};

  if (provider === "cloudflare") {
    if (state.apiToken.trim()) result.apiToken = state.apiToken.trim();
  } else if (provider === "dnspod") {
    if (state.secretId.trim()) result.secretId = state.secretId.trim();
    if (state.secretKey.trim()) result.secretKey = state.secretKey.trim();
  } else if (provider === "route53") {
    if (state.accessKeyId.trim()) result.accessKeyId = state.accessKeyId.trim();
    if (state.accessKeySecret.trim()) {
      result.secretAccessKey = state.accessKeySecret.trim();
    }
    if (state.region.trim()) result.region = state.region.trim();
  } else if (provider === "webhook") {
    if (state.token.trim()) result.token = state.token.trim();
  } else {
    if (state.accessKeyId.trim()) result.accessKeyId = state.accessKeyId.trim();
    if (state.accessKeySecret.trim()) result.accessKeySecret = state.accessKeySecret.trim();
  }

  if (state.endpoint.trim()) {
    result.endpoint = state.endpoint.trim();
  }

  return result;
}

export function credentialsInvalid(
  provider: string,
  state: IssuerCredentialState,
  required: boolean,
): boolean {
  if (provider === "http01") {
    return false;
  }

  if (!required && !hasCredentialInput(state)) {
    return false;
  }

  if (provider === "cloudflare") {
    return !state.apiToken.trim();
  }

  if (provider === "dnspod") {
    return !state.secretId.trim() || !state.secretKey.trim();
  }

  if (provider === "webhook") {
    return !state.endpoint.trim();
  }

  return !state.accessKeyId.trim() || !state.accessKeySecret.trim();
}
