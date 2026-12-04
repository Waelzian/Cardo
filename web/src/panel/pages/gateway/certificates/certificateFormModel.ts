import type { CertificatePayload } from "@/panel/api";
import type { GatewayCertificate } from "@/shared/api/types";
import type { PendingPair } from "./CertificateMaterialFields";

export type CertificateFormValues = {
  certificate: GatewayCertificate | null;
  systemManaged: boolean;
  source: string;
  name: string;
  usage: string;
  sniList: string[];
  protocols: string[];
  clientCa: string;
  clearClientCa: boolean;
  clientDepth: number;
  pairs: PendingPair[];
  acmeIssuerId: string;
  domains: string[];
  autoRenew: boolean;
};

export function splitValues(text: string): string[] {
  return text
    .split(/[\s,]+/)
    .map((item) => item.trim())
    .filter(Boolean);
}

/** ACME drafts never include material, and system-managed edits keep server fields intact. */
export function buildCertificatePayload(values: CertificateFormValues): CertificatePayload {
  const acme = values.source === "acme";
  const common = {
    name: values.name.trim(),
    usage: acme ? "server" : values.usage,
    sslProtocols: values.protocols,
    clientDepth: values.clientDepth,
    acmeIssuerId: acme ? values.acmeIssuerId || null : null,
    acmeDomains: acme ? values.domains : [],
    autoRenew: acme ? values.autoRenew : false,
  };

  if (values.systemManaged && values.certificate) {
    const certificate = values.certificate;

    return {
      ...common,
      usage: certificate.usage,
      source: "acme",
      pairs: null,
      snis: certificate.snis,
      sslProtocols: certificate.sslProtocols,
      clientDepth: certificate.clientDepth,
      clientCa: null,
      acmeDomains: certificate.acmeDomains,
    };
  }

  if (acme) {
    return {
      ...common,
      source: "acme",
      pairs: null,
      snis: [],
      clientCa: null,
    };
  }

  return {
    ...common,
    source: "manual",
    pairs: values.pairs
      .filter((pair) => pair.cert.trim() && pair.key.trim())
      .map((pair) => ({ cert: pair.cert.trim(), key: pair.key.trim() })),
    snis: values.usage === "server"
      ? values.sniList.map((sni) => sni.toLowerCase())
      : [],
    clientCa: values.clearClientCa ? null : values.clientCa.trim() || null,
    acmeIssuerId: null,
    acmeDomains: [],
    autoRenew: false,
  };
}
