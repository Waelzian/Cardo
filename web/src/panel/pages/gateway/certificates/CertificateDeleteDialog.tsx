import { useQuery } from "@tanstack/react-query";
import { certificatesApi, errorMessage } from "@/panel/api";
import type { GatewayCertificate } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import "./CertificateForm.css";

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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            onClick={onConfirm}
            busy={busy}
            disabled={usage.isLoading || usage.isError || blocked}
          >
            {busy ? t("common.saving") : t("common.delete")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.certificates.deleteConfirm")}</p>

        {usage.isError ? (
          <p className="f-notice f-notice--danger" role="alert">
            {errorMessage(usage.error)}
          </p>
        ) : null}

        {usage.isLoading ? <p className="f-field__hint">{t("common.loading")}</p> : null}

        {data?.blockers.length ? (
          <div className="f-notice f-notice--danger" role="alert">
            <ul className="cert-impact">
              {data.blockers.map((code) => (
                <li key={code}>{blockerKeys[code] ? t(blockerKeys[code]) : code}</li>
              ))}
            </ul>
          </div>
        ) : null}

        {data && !blocked && !data.upstreams.length && !data.routes.length ? (
          <p className="f-field__hint">{t("gateway.certificates.delete.noImpact")}</p>
        ) : null}

        {data?.upstreams.length ? (
          <section className="cert-impact">
            <h3>{t("gateway.certificates.delete.upstreams")}</h3>
            <ul>
              {data.upstreams.map((item) => (
                <li key={item.id}>{item.name}</li>
              ))}
            </ul>
          </section>
        ) : null}

        {data?.routes.length ? (
          <section className="cert-impact">
            <h3>{t("gateway.certificates.delete.routes")}</h3>
            <ul>
              {data.routes.map((item) => (
                <li key={item.id}>
                  {item.applicationName ? `${item.applicationName} / ` : ""}
                  {item.name}
                  {item.matchedHosts.length > 0 ? (
                    <span className="f-field__hint"> · {item.matchedHosts.join(", ")}</span>
                  ) : null}
                </li>
              ))}
            </ul>
          </section>
        ) : null}

        {data?.uncoveredSnis.length ? (
          <section className="cert-impact">
            <h3>{t("gateway.certificates.delete.uncovered")}</h3>
            <p className="f-field__hint">{data.uncoveredSnis.join(", ")}</p>
          </section>
        ) : null}

        {data?.warnings.map((warning) => (
          <p className="f-notice" key={warning}>{warning}</p>
        ))}
      </div>
    </Modal>
  );
}
