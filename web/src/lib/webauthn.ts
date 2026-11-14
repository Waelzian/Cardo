/**
 * WebAuthn 浏览器侧适配。服务端按 Fido2 的 JSON 契约下发 base64url 字段，
 * 这里负责与浏览器 API 的 ArrayBuffer 互转，并补齐库要求的必填字段。
 */

interface CredentialDescriptorJson {
  type: string;
  id: string;
  transports?: string[];
}

function fromBase64Url(value: string): ArrayBuffer {
  const base64 = value.replace(/-/g, '+').replace(/_/g, '/');
  const padded = base64 + '='.repeat((4 - (base64.length % 4)) % 4);
  const binary = atob(padded);
  const bytes = new Uint8Array(binary.length);
  for (let index = 0; index < binary.length; index += 1) {
    bytes[index] = binary.charCodeAt(index);
  }
  return bytes.buffer;
}

function toBase64Url(buffer: ArrayBuffer): string {
  const bytes = new Uint8Array(buffer);
  let binary = '';
  for (let index = 0; index < bytes.length; index += 1) {
    binary += String.fromCharCode(bytes[index]);
  }
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

function toDescriptors(items: CredentialDescriptorJson[] | undefined) {
  return (items ?? []).map((item) => ({
    type: item.type,
    id: fromBase64Url(item.id),
    ...(item.transports ? { transports: item.transports } : {}),
  }));
}

export function isPasskeySupported(): boolean {
  return typeof window !== 'undefined' && typeof window.PublicKeyCredential !== 'undefined';
}

export async function createPasskey(options: any): Promise<unknown> {
  const publicKey = {
    challenge: fromBase64Url(options.challenge),
    rp: options.rp,
    user: { ...options.user, id: fromBase64Url(options.user.id) },
    pubKeyCredParams: options.pubKeyCredParams,
    timeout: options.timeout,
    attestation: options.attestation ?? 'none',
    authenticatorSelection: options.authenticatorSelection,
    excludeCredentials: toDescriptors(options.excludeCredentials),
    ...(options.extensions ? { extensions: options.extensions } : {}),
  } as PublicKeyCredentialCreationOptions;

  const credential = (await navigator.credentials.create({ publicKey })) as PublicKeyCredential | null;
  if (!credential) {
    throw new Error('未创建 Passkey。');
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

export async function getPasskeyAssertion(options: any): Promise<unknown> {
  const publicKey = {
    challenge: fromBase64Url(options.challenge),
    timeout: options.timeout,
    rpId: options.rpId,
    allowCredentials: toDescriptors(options.allowCredentials),
    userVerification: options.userVerification ?? 'preferred',
    ...(options.extensions ? { extensions: options.extensions } : {}),
  } as PublicKeyCredentialRequestOptions;

  const credential = (await navigator.credentials.get({ publicKey })) as PublicKeyCredential | null;
  if (!credential) {
    throw new Error('未选择 Passkey。');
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
      case 'NotAllowedError':
        return '操作已取消，或该设备不支持 Passkey。';
      case 'InvalidStateError':
        return '该设备上已存在这个 Passkey。';
      case 'SecurityError':
        return '当前访问地址与平台的访问地址不一致，无法使用 Passkey。';
      default:
        return `Passkey 操作失败：${error.message}`;
    }
  }

  return error instanceof Error ? error.message : 'Passkey 操作失败。';
}
