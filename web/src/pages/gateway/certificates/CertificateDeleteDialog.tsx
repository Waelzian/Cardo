import { useQuery } from "@tanstack/react-query";
import { certificatesApi, errorMessage } from "@/api";
import type { GatewayCertificate } from "@/api/types";
import { Modal } from "@/components/ui/Modal";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

const blockerKeys: Record<string, MessageKey> = {
  issuance_in_progress: "gateway.certificates.delete.blockedIssuing",
  upstream_reference: "gateway.certificates.delete.blockedUpstream",
  route_coverage_missing: "gateway.certificates.delete.blockedRoute",
};

export function CertificateDeleteDialog({
  certificate,
  busy,
  onConfirm,
  onClose,
}: {
  certificate: GatewayCertificate;
  busy: boolean;
  onConfirm: () => void;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const usage = useQuery({
    queryKey: ["gateway-certificate-usage", certificate.id],
    queryFn: () => certificatesApi.usage(certificate.id),
    staleTime: 10_000,
  });

  const blocked = (usage.data?.blockers.length ?? 0) > 0;
  const data = usage.data;

  return (
    <Modal
      title={t("gateway.certificates.delete.title")}
      description={certificate.name}
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={onConfirm}
            disabled={busy || usage.isLoading || usage.isError || blocked}
          >
            {busy ? t("common.saving") : t("common.delete")}
          </button>
        </>
      }
    >
      <div className="stack">
        <p className="hint">{t("gateway.certificates.deleteConfirm")}</p>

        {usage.isError ? (
          <div className="notice notice--error" role="alert">
            {errorMessage(usage.error)}
          </div>
        ) : null}

        {usage.isLoading ? <p className="hint">{t("common.loading")}</p> : null}

        {data?.blockers.length ? (
          <div className="notice notice--error" role="alert">
            <ul>
              {data.blockers.map((code) => (
                <li key={code}>{blockerKeys[code] ? t(blockerKeys[code]) : code}</li>
              ))}
            </ul>
          </div>
        ) : null}

        {data && !blocked && !data.upstreams.length && !data.routes.length ? (
          <p className="hint">{t("gateway.certificates.delete.noImpact")}</p>
        ) : null}

        {data?.upstreams.length ? (
          <section>
            <h3>{t("gateway.certificates.delete.upstreams")}</h3>
            <ul className="impact-list">
              {data.upstreams.map((item) => (
                <li key={item.id}>{item.name}</li>
              ))}
            </ul>
          </section>
        ) : null}

        {data?.routes.length ? (
          <section>
            <h3>{t("gateway.certificates.delete.routes")}</h3>
            <ul className="impact-list">
              {data.routes.map((item) => (
                <li key={item.id}>
                  {item.applicationName ? `${item.applicationName} / ` : ""}
                  {item.name}
                  {item.matchedHosts.length > 0 ? (
                    <span className="hint"> · {item.matchedHosts.join(", ")}</span>
                  ) : null}
                </li>
              ))}
            </ul>
          </section>
        ) : null}

        {data?.uncoveredSnis.length ? (
          <section>
            <h3>{t("gateway.certificates.delete.uncovered")}</h3>
            <p className="hint">{data.uncoveredSnis.join(", ")}</p>
          </section>
        ) : null}

        {data?.warnings.map((warning) => (
          <div className="notice" key={warning}>
            {warning}
          </div>
        ))}
      </div>
    </Modal>
  );
}
