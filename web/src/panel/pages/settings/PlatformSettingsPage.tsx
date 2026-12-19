import { useQuery } from "@tanstack/react-query";
import { settingsApi } from "@/panel/api";
import { useSession } from "@/panel/hooks/panelSession";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { BreakGlassCard } from "./BreakGlassCard";
import { ControlSettingsForm } from "./ControlSettingsForm";
import { AlertChannelsSection } from "./AlertChannelsSection";
import { PlatformInfoPanel } from "../identity/settings/PlatformInfoPanel";
import "../identity/shared/IdentityWorkspace.css";

export function PlatformSettingsPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const canWrite = hasPermission(user, "platform.settings.write");
  const canManageBreakGlass = user?.breakGlass !== true
    && hasPermission(user, "platform.admin");
  const settings = useQuery({
    queryKey: ["control-settings"],
    queryFn: settingsApi.control,
  });

  return (
    <div className="workspace-page">
      <WorkspaceHeading
        title={t("settings.platformTitle")}
        description={t("settings.platformSubtitle")}
      />

      {settings.isError && !settings.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("settings.loadError")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={() => { void settings.refetch(); }}>
            {t("common.retry")}
          </Button>
        </div>
      ) : settings.data ? (
        <ControlSettingsForm data={settings.data} canWrite={canWrite} />
      ) : (
        <FormSkeleton label={t("common.loading")} fields={3} />
      )}

      {settings.data ? <AlertChannelsSection canWrite={canWrite} /> : null}

      {canManageBreakGlass ? <BreakGlassCard /> : null}

      <PlatformInfoPanel />
    </div>
  );
}
