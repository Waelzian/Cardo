/**
 * WebAuthn browser adapter. The server sends base64url fields using the Fido2
 * JSON contract; this module converts them to ArrayBuffers and back.
 */

interface CredentialDescriptorJson {
  type: string;
  id: string;
  transports?: string[];
}

function fromBase64Url(value: string): ArrayBuffer {
  const base64 = value.replace(/-/g, "+").replace(/_/g, "/");
  const padded = base64 + "=".repeat((4 - (base64.length % 4)) % 4);
  const binary = atob(padded);
  const bytes = new Uint8Array(binary.length);
  for (let index = 0; index < binary.length; index += 1) {
    bytes[index] = binary.charCodeAt(index);
  }
  return bytes.buffer;
}

function toBase64Url(buffer: ArrayBuffer): string {
  const bytes = new Uint8Array(buffer);
  let binary = "";
  for (let index = 0; index < bytes.length; index += 1) {
    binary += String.fromCharCode(bytes[index]);
  }
  return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function toDescriptors(items: CredentialDescriptorJson[] | undefined) {
  return (items ?? []).map((item) => ({
    type: item.type,
    id: fromBase64Url(item.id),
    ...(item.transports ? { transports: item.transports } : {}),
  }));
}

export function isPasskeySupported(): boolean {
  return typeof window !== "undefined" && typeof window.PublicKeyCredential !== "undefined";
}

export async function createPasskey(options: Record<string, unknown>): Promise<unknown> {
  const user = options.user as { id: string; name: string; displayName: string };
  const publicKey = {
    challenge: fromBase64Url(options.challenge as string),
    rp: options.rp,
    user: { ...user, id: fromBase64Url(user.id) },
    pubKeyCredParams: options.pubKeyCredParams,
    timeout: options.timeout,
    attestation: options.attestation ?? "none",
    authenticatorSelection: options.authenticatorSelection,
    excludeCredentials: toDescriptors(
      options.excludeCredentials as CredentialDescriptorJson[] | undefined,
    ),
    ...(options.extensions ? { extensions: options.extensions } : {}),
  } as PublicKeyCredentialCreationOptions;

  const credential = (await navigator.credentials.create({
    publicKey,
  })) as PublicKeyCredential | null;

  if (!credential) {
    throw new Error("未创建通行密钥。");
  }

  const response = credential.response as AuthenticatorAttestationResponse;

  return {
    id: credential.id,
    rawId: toBase64Url(credential.rawId),
    type: credential.type,
    response: {
      attestationObject: toBase64Url(response.attestationObject),
      clientDataJSON: toBase64Url(response.clientDataJSON),
      transports: response.getTransports ? response.getTransports() : [],
    },
    clientExtensionResults: credential.getClientExtensionResults?.() ?? {},
  };
}

export async function getPasskeyAssertion(options: Record<string, unknown>): Promise<unknown> {
  const publicKey = {
    challenge: fromBase64Url(options.challenge as string),
    timeout: options.timeout,
    rpId: options.rpId,
    allowCredentials: toDescriptors(
      options.allowCredentials as CredentialDescriptorJson[] | undefined,
    ),
    userVerification: options.userVerification ?? "preferred",
    ...(options.extensions ? { extensions: options.extensions } : {}),
  } as PublicKeyCredentialRequestOptions;

  const credential = (await navigator.credentials.get({
    publicKey,
  })) as PublicKeyCredential | null;

  if (!credential) {
    throw new Error("未选择通行密钥。");
  }

  const response = credential.response as AuthenticatorAssertionResponse;

  return {
    id: credential.id,
    rawId: toBase64Url(credential.rawId),
    type: credential.type,
    response: {
      authenticatorData: toBase64Url(response.authenticatorData),
      clientDataJSON: toBase64Url(response.clientDataJSON),
      signature: toBase64Url(response.signature),
      userHandle: response.userHandle ? toBase64Url(response.userHandle) : null,
    },
    clientExtensionResults: credential.getClientExtensionResults?.() ?? {},
  };
}

export function describePasskeyError(error: unknown): string {
  if (error instanceof DOMException) {
    switch (error.name) {
      case "NotAllowedError":
        return "操作已取消，或该设备不支持通行密钥。";
      case "InvalidStateError":
        return "该设备上已存在这张通行密钥。";
      case "SecurityError":
        return "当前地址无法使用通行密钥，请改用密码。";
      default:
        return "通行密钥操作失败。";
    }
  }

  return error instanceof Error ? error.message : "通行密钥操作失败。";
}
