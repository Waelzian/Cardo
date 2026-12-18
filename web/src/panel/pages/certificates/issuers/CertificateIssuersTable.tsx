import type { CertificateIssuer } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

const directoryKeys: Record<string, MessageKey> = {
  "letsencrypt-staging": "settings.certificateIssuers.directoryStaging",
  "letsencrypt-production": "settings.certificateIssuers.directoryProduction",
};

const providerKeys: Record<string, MessageKey> = {
  cloudflare: "settings.certificateIssuers.provider.cloudflare",
  aliyun: "settings.certificateIssuers.provider.aliyun",
  dnspod: "settings.certificateIssuers.provider.dnspod",
  route53: "settings.certificateIssuers.provider.route53",
  webhook: "settings.certificateIssuers.provider.webhook",
  http01: "settings.certificateIssuers.provider.http01",
};

export function issuerDirectoryLabel(
  directory: string,
  t: (key: MessageKey) => string,
): string {
  const key = directoryKeys[directory];
  return key ? t(key) : directory;
}

export function CertificateIssuersTable({ rows, testingId, canWrite, onEdit, onTest, onDelete, onCreate }: {
  rows: CertificateIssuer[];
  testingId: string | null;
  canWrite: boolean;
  onEdit: (issuer: CertificateIssuer) => void;
  onTest: (issuer: CertificateIssuer) => void;
  onDelete: (issuer: CertificateIssuer) => void;
  onCreate?: () => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("settings.certificateIssuers.empty")}
        description={t("settings.certificateIssuers.emptyHint")}
        action={onCreate ? <Button size="small" variant="secondary" onClick={onCreate}>
          {t("settings.certificateIssuers.new")}
        </Button> : null}
      />
    );
  }

  const columns: ResourceColumn<CertificateIssuer>[] = [
    {
      key: "name",
      label: t("common.name"),
      rowHeader: true,
      cell: (issuer) => (
        <div className="workspace-record">
          <b>{issuer.name}</b>
          <small className="mono">{issuer.id.slice(0, 8)}</small>
        </div>
      ),
    },
    {
      key: "provider",
      label: t("settings.certificateIssuers.provider"),
      cell: (issuer) => (
        <StatusBadge>
          {providerKeys[issuer.provider] ? t(providerKeys[issuer.provider]) : issuer.provider}
        </StatusBadge>
      ),
    },
    {
      key: "directory",
      label: t("settings.certificateIssuers.directory"),
      cell: (issuer) => issuerDirectoryLabel(issuer.acmeDirectory, t),
    },
    { key: "email", label: t("settings.certificateIssuers.accountEmail"), cell: (issuer) => issuer.accountEmail },
    { key: "lead", label: t("settings.certificateIssuers.renewalLeadDays"), cell: (issuer) => issuer.renewalLeadDays },
    { key: "count", label: t("settings.certificateIssuers.certificateCount"), cell: (issuer) => issuer.certificateCount },
    {
      key: "credentials",
      label: t("settings.certificateIssuers.credentials"),
      cell: (issuer) => (
        <StatusBadge tone={issuer.hasCredentials ? "neutral" : "warning"}>
          {issuer.hasCredentials
            ? t("settings.certificateIssuers.credentialsSaved")
            : t("settings.certificateIssuers.credentialsMissing")}
        </StatusBadge>
      ),
    },
    {
      key: "status",
      label: t("common.status"),
      cell: (issuer) => <StatusBadge tone={issuer.enabled ? "success" : "neutral"}>
        {issuer.enabled ? t("common.enabled") : t("common.disabled")}
      </StatusBadge>,
    },
    {
      key: "actions",
      label: "",
      cell: (issuer) => canWrite ? (
        <span className="workspace-inline-actions">
          <Button size="small" variant="quiet" busy={testingId === issuer.id}
            disabled={!issuer.hasCredentials} onClick={() => onTest(issuer)}>
            {testingId === issuer.id
              ? t("settings.certificateIssuers.testing")
              : t("settings.certificateIssuers.test")}
          </Button>
          <Button size="small" variant="quiet" onClick={() => onEdit(issuer)}>{t("common.edit")}</Button>
          <Button size="small" variant="danger" onClick={() => onDelete(issuer)}>{t("common.delete")}</Button>
        </span>
      ) : null,
    },
  ];

  return <ResourceTable caption={t("settings.certificateIssuers.listTitle")} rows={rows}
    columns={columns} rowKey={(issuer) => issuer.id} />;
}
