import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { settingsApi } from "@/panel/api";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { LoadError } from "@/shared/components/ui/LoadError";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { BrandingSettingsForm } from "./BrandingSettingsForm";
import { OidcSettingsForm } from "./OidcSettingsForm";
import { PlatformInfoPanel } from "./PlatformInfoPanel";
import { ProtocolSettingsPanel } from "./ProtocolSettingsPanel";
import { SecuritySettingsForm } from "./SecuritySettingsForm";
import "../shared/IdentityWorkspace.css";

type Tab = "branding" | "security" | "oidc" | "advanced" | "info";

export function SettingsPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const [tab, setTab] = useState<Tab>("branding");
  const canWrite = hasPermission(user, "platform.settings.write");

  const branding = useQuery({
    queryKey: ["settings-branding"],
    queryFn: settingsApi.branding,
    enabled: tab === "branding",
  });
  const security = useQuery({
    queryKey: ["settings-security"],
    queryFn: settingsApi.security,
    enabled: tab === "security",
  });
  const oidc = useQuery({
    queryKey: ["settings-oidc"],
    queryFn: settingsApi.oidc,
    enabled: tab === "oidc",
  });

  const tabs = [
    { key: "branding" as const, label: t("settings.tabBranding") },
    { key: "security" as const, label: t("settings.tabSecurity") },
    { key: "oidc" as const, label: t("settings.tabOidc") },
    { key: "advanced" as const, label: t("settings.tabAdvanced") },
    { key: "info" as const, label: t("settings.tabInfo") },
  ];

  const loadError = (query: { error: unknown; refetch: () => unknown }) => (
    <LoadError
      title={t("settings.loadError")}
      message={t("common.loadFailed")}
      onRetry={() => { void query.refetch(); }}
    />
  );

  return (
    <div className="workspace-page">
      <WorkspaceHeading title={t("settings.identityTitle")} description={t("settings.identitySubtitle")} />
      <FocusTabs items={tabs} value={tab} onChange={setTab} ariaLabel={t("settings.identityTitle")} />

      {tab === "branding" ? (
        branding.isError && !branding.data ? loadError(branding) : branding.data ? (
          <BrandingSettingsForm data={branding.data} canWrite={canWrite} />
        ) : <FormSkeleton label={t("common.loading")} fields={3} />
      ) : null}

      {tab === "security" ? (
        security.isError && !security.data ? loadError(security) : security.data ? (
          <SecuritySettingsForm data={security.data} canWrite={canWrite} />
        ) : <FormSkeleton label={t("common.loading")} fields={3} />
      ) : null}

      {tab === "oidc" ? (
        oidc.isError && !oidc.data ? loadError(oidc) : oidc.data ? (
          <OidcSettingsForm data={oidc.data} canWrite={canWrite} />
        ) : <FormSkeleton label={t("common.loading")} fields={3} />
      ) : null}

      {tab === "advanced" ? <ProtocolSettingsPanel /> : null}

      {tab === "info" ? <PlatformInfoPanel /> : null}
    </div>
  );
}
