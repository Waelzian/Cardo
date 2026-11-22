import type { CertificateIssuer } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

const directoryKeys: Record<string, MessageKey> = {
  "letsencrypt-staging": "settings.certificateIssuers.directoryStaging",
  "letsencrypt-production": "settings.certificateIssuers.directoryProduction",
};

export function issuerDirectoryLabel(
  directory: string,
  t: (key: MessageKey) => string,
): string {
  const key = directoryKeys[directory];
  return key ? t(key) : directory;
}

export function CertificateIssuersTable({
  rows,
  testingId,
  canWrite,
  onEdit,
  onTest,
  onDelete,
}: {
  rows: CertificateIssuer[];
  testingId: string | null;
  canWrite: boolean;
  onEdit: (issuer: CertificateIssuer) => void;
  onTest: (issuer: CertificateIssuer) => void;
  onDelete: (issuer: CertificateIssuer) => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("settings.certificateIssuers.empty")}</h2>
        <p>{t("settings.certificateIssuers.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("common.name")}</th>
            <th scope="col">{t("settings.certificateIssuers.provider")}</th>
            <th scope="col">{t("settings.certificateIssuers.directory")}</th>
            <th scope="col">{t("settings.certificateIssuers.accountEmail")}</th>
            <th scope="col">{t("settings.certificateIssuers.renewalLeadDays")}</th>
            <th scope="col">{t("settings.certificateIssuers.certificateCount")}</th>
            <th scope="col">{t("settings.certificateIssuers.credentials")}</th>
            <th scope="col">{t("common.status")}</th>
            <th scope="col">{t("common.actions")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.id}>
              <td>
                <div className="cell-primary">
                  <b>{row.name}</b>
                  <span className="tnum">{row.id.slice(0, 8)}</span>
                </div>
              </td>
              <td>
                <span className="tag">{row.provider}</span>
              </td>
              <td className="tnum">{issuerDirectoryLabel(row.acmeDirectory, t)}</td>
              <td>{row.accountEmail}</td>
              <td className="cell-num">{row.renewalLeadDays}</td>
              <td className="cell-num">{row.certificateCount}</td>
              <td>
                <span className={row.hasCredentials ? "tag" : "tag tag--dim"}>
                  {row.hasCredentials
                    ? t("settings.certificateIssuers.credentialsSaved")
                    : t("settings.certificateIssuers.credentialsMissing")}
                </span>
              </td>
              <td>
                <StatusMark status={row.enabled ? "active" : "disabled"} />
              </td>
              <td className="cell-action">
                {canWrite ? (
                  <div className="row-actions">
                    <button
                      type="button"
                      className="btn btn-small btn-quiet"
                      onClick={() => onTest(row)}
                      disabled={!row.hasCredentials || testingId === row.id}
                    >
                      {testingId === row.id
                        ? t("settings.certificateIssuers.testing")
                        : t("settings.certificateIssuers.test")}
                    </button>
                    <button type="button" className="btn btn-small" onClick={() => onEdit(row)}>
                      {t("common.edit")}
                    </button>
                    <button
                      type="button"
                      className="btn btn-small btn-quiet"
                      onClick={() => onDelete(row)}
                    >
                      {t("common.delete")}
                    </button>
                  </div>
                ) : null}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
