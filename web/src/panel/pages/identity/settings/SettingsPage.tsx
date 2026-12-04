import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { settingsApi } from "@/panel/api";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { BrandingSettingsForm } from "./BrandingSettingsForm";
import { OidcSettingsForm } from "./OidcSettingsForm";
import { PlatformInfoPanel } from "./PlatformInfoPanel";
import { SecuritySettingsForm } from "./SecuritySettingsForm";
import "../shared/IdentityWorkspace.css";

type Tab = "branding" | "security" | "oidc" | "info";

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
    { key: "info" as const, label: t("settings.tabInfo") },
  ];

  return (
    <div className="identity-workspace">
      <WorkspaceHeading title={t("settings.identityTitle")} description={t("settings.identitySubtitle")} />
      <FocusTabs items={tabs} value={tab} onChange={setTab} ariaLabel={t("settings.identityTitle")} />

      {tab === "branding" ? (
        branding.isError && !branding.data ? (
          <LoadError onRetry={() => { void branding.refetch(); }} />
        ) : branding.data ? (
          <BrandingSettingsForm data={branding.data} canWrite={canWrite} />
        ) : <FormSkeleton label={t("common.loading")} fields={3} />
      ) : null}

      {tab === "security" ? (
        security.isError && !security.data ? (
          <LoadError onRetry={() => { void security.refetch(); }} />
        ) : security.data ? (
          <SecuritySettingsForm data={security.data} canWrite={canWrite} />
        ) : <FormSkeleton label={t("common.loading")} fields={3} />
      ) : null}

      {tab === "oidc" ? (
        oidc.isError && !oidc.data ? (
          <LoadError onRetry={() => { void oidc.refetch(); }} />
        ) : oidc.data ? (
          <OidcSettingsForm data={oidc.data} canWrite={canWrite} />
        ) : <FormSkeleton label={t("common.loading")} fields={3} />
      ) : null}

      {tab === "info" ? <PlatformInfoPanel /> : null}
    </div>
  );
}

function LoadError({ onRetry }: { onRetry: () => void }) {
  const { t } = useI18n();
  return (
    <div className="f-load-error" role="alert">
      <h2>{t("settings.loadError")}</h2>
      <p>{t("common.loadFailed")}</p>
      <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
    </div>
  );
}
