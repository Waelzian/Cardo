import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type CertificateTab = "certificates" | "issuers";

/** Certificate center tabs; the issuers tab is hidden without settings read. */
export function CertificateTabs({ tab, showIssuers, onTab }: {
  tab: CertificateTab;
  showIssuers: boolean;
  onTab: (tab: CertificateTab) => void;
}) {
  const { t } = useI18n();
  const items: { key: CertificateTab; label: string }[] = [
    { key: "certificates", label: t("certificates.tabCertificates") },
  ];

  if (showIssuers) {
    items.push({ key: "issuers", label: t("certificates.tabIssuers") });
  }

  return (
    <FocusTabs
      items={items}
      value={tab}
      onChange={onTab}
      ariaLabel={t("certificates.title")}
    />
  );
}
