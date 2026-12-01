import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { settingsApi } from "@/api";
import { WorkspaceHeading } from "@/components/layout/FocusWorkspace";
import { Button } from "@/components/ui/Button";
import { FormSkeleton } from "@/components/ui/Feedback";
import { FocusTabs } from "@/components/ui/FocusTabs";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { OidcSettingsForm } from "./OidcSettingsForm";
import { PlatformInfoPanel } from "./PlatformInfoPanel";
import { PlatformSettingsForm } from "./PlatformSettingsForm";
import { SecuritySettingsForm } from "./SecuritySettingsForm";
import "../shared/IdentityWorkspace.css";

type Tab = "platform" | "security" | "oidc" | "info";

export function SettingsPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const [tab, setTab] = useState<Tab>("platform");
  const canWrite = hasPermission(user, "platform.settings.write");

  const platform = useQuery({
    queryKey: ["settings-platform"],
    queryFn: settingsApi.platform,
    enabled: tab === "platform",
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
    { key: "platform" as const, label: t("settings.tabPlatform") },
    { key: "security" as const, label: t("settings.tabSecurity") },
    { key: "oidc" as const, label: t("settings.tabOidc") },
    { key: "info" as const, label: t("settings.tabInfo") },
  ];

  return (
    <div className="identity-workspace">
      <WorkspaceHeading title={t("settings.title")} description={t("settings.subtitle")} />
      <FocusTabs items={tabs} value={tab} onChange={setTab} ariaLabel={t("settings.title")} />

      {tab === "platform" ? (
        platform.isError && !platform.data ? (
          <LoadError onRetry={() => { void platform.refetch(); }} />
        ) : platform.data ? (
          <PlatformSettingsForm data={platform.data} canWrite={canWrite} />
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
