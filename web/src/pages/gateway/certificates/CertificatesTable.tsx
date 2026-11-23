import type { GatewayCertificate } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { certificateDaysLeft, certificateHosts, certificateStatus } from "./certificateFormat";

export function CertificatesTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: GatewayCertificate[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.certificates.empty")}</h2>
        <p>{t("gateway.certificates.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("common.name")}</th>
            <th scope="col">{t("gateway.certificates.table.usage")}</th>
            <th scope="col">{t("gateway.certificates.table.source")}</th>
            <th scope="col">SNI</th>
            <th scope="col">{t("gateway.certificates.table.expires")}</th>
            <th scope="col">{t("common.status")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const selected = row.id === selectedId;
            const status = certificateStatus(row.status);
            const days = certificateDaysLeft(row.expiresAt);

            return (
              <tr
                key={row.id}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(row.id)}
                aria-selected={selected}
              >
                <td>
                  <div className="cell-primary">
                    <b>{row.name}</b>
                    <span className="tnum">{row.id.slice(0, 8)}</span>
                  </div>
                </td>
                <td>
                  <span className="tag">{labels.certificateUsage(row.usage)}</span>
                </td>
                <td>
                  <span className={row.systemManaged ? "tag" : "tag tag--dim"}>
                    {labels.certificateSource(row.source)}
                  </span>
                </td>
                <td>{certificateHosts(row.snis, row.acmeDomains)}</td>
                <td className="tnum">
                  <div>{formatDateTime(row.expiresAt, lang)}</div>
                  {days !== null ? (
                    <div className="hint">
                      {days < 0
                        ? t("gateway.certificates.expiredDays", { days: -days })
                        : t("gateway.certificates.remainingDays", { days })}
                    </div>
                  ) : null}
                </td>
                <td>
                  <StatusMark status={status.status} label={t(status.key)} />
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
