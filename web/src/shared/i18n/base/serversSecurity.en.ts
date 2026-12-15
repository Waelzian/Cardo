import type { serversSecurityZh } from "./serversSecurity.zh";

export const serversSecurityEn: Record<keyof typeof serversSecurityZh, string> = {
  "servers.security.title": "Agent and certificate",
  "servers.security.readOnly": "Read-only mode",
  "servers.security.readOnlyHint": "While enabled the agent rejects change actions and terminal sessions.",
  "servers.security.certificate": "Agent certificate",
  "servers.security.serial": "Certificate serial",
  "servers.security.issuedAt": "Issued at",
  "servers.security.expiresAt": "Valid until",
  "servers.security.previousSerial": "Grace serial",
  "servers.security.notEnrolled": "This node has not enrolled yet.",
  "servers.security.reissue": "Reissue enrollment token",
  "servers.security.reissueHint": "After reissuing, the previous certificate stays valid until the next agent heartbeat; revoke to disconnect immediately.",
  "servers.security.revoke": "Revoke agent certificate",
  "servers.security.revokeConfirm": "The agent goes offline immediately and must enroll again to recover.",
  "servers.security.reissued": "A new enrollment token was issued.",
  "servers.security.revoked": "The agent certificate was revoked.",
  "servers.security.revokedState": "The agent certificate is revoked; the node cannot reconnect.",
  "servers.security.revokedAt": "Revoked at",
  "servers.security.revokedHint": "Reissue an enrollment token and run the enrollment command on the node. Tokens and certificates issued before revocation are not restored automatically.",
  "servers.security.toggleReadOnly": "Toggle read-only",
};
