import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { settingsApi } from "@/api";
import { LoadingBlock } from "@/components/layout/Field";
import { PageHeader } from "@/components/layout/PageHeader";
import { Tabs } from "@/components/layout/Tabs";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { OidcSettingsForm } from "./OidcSettingsForm";
import { PlatformInfoPanel } from "./PlatformInfoPanel";
import { PlatformSettingsForm } from "./PlatformSettingsForm";
import { SecuritySettingsForm } from "./SecuritySettingsForm";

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

  return (
    <div className="page">
      <PageHeader title={t("settings.title")} subtitle={t("settings.subtitle")} />

      <Tabs
        value={tab}
        onChange={setTab}
        ariaLabel={t("settings.title")}
        items={[
          { key: "platform", label: t("settings.tabPlatform") },
          { key: "security", label: t("settings.tabSecurity") },
          { key: "oidc", label: t("settings.tabOidc") },
          { key: "info", label: t("settings.tabInfo") },
        ]}
      />

      <div style={{ flex: 1, minHeight: 0, overflow: "auto", marginTop: 16, paddingBottom: 8 }}>
        {tab === "platform" ? (
          platform.data ? (
            <PlatformSettingsForm data={platform.data} canWrite={canWrite} />
          ) : (
            <LoadingBlock label={t("common.loading")} />
          )
        ) : null}

        {tab === "security" ? (
          security.data ? (
            <SecuritySettingsForm data={security.data} canWrite={canWrite} />
          ) : (
            <LoadingBlock label={t("common.loading")} />
          )
        ) : null}

        {tab === "oidc" ? (
          oidc.data ? (
            <OidcSettingsForm data={oidc.data} canWrite={canWrite} />
          ) : (
            <LoadingBlock label={t("common.loading")} />
          )
        ) : null}

        {tab === "info" ? <PlatformInfoPanel /> : null}
      </div>
    </div>
  );
}
