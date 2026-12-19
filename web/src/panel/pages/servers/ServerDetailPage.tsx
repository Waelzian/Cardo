import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { errorMessage, serversApi } from "@/panel/api";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { ActionMenu, type ActionMenuItem } from "@/shared/components/ui/ActionMenu";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
import { LoadError } from "@/shared/components/ui/LoadError";
import { FocusTabs, type FocusTabItem } from "@/shared/components/ui/FocusTabs";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { AgentStatusBadge, ReadOnlyBadge } from "./ServerBits";
import { NodeGrantsDialog } from "./NodeGrantsDialog";
import { ServerEnrollDialog } from "./ServerEnrollDialog";
import { ServerFormDialog } from "./ServerFormDialog";
import { ServerHeroStrip } from "./ServerHeroStrip";
import { isOnline } from "./serverFormat";
import { ServerAppsTab } from "./tabs/ServerAppsTab";
import { ServerFilesTab } from "./tabs/ServerFilesTab";
import { ServerInventoryTab } from "./tabs/ServerInventoryTab";
import { ServerOpsTab } from "./tabs/ServerOpsTab";
import { ServerProcessesTab } from "./tabs/ServerProcessesTab";
import { ServerSecurityTab } from "./tabs/ServerSecurityTab";
import { ServerTelemetryTab } from "./tabs/ServerTelemetryTab";
import { ServerTerminalTab } from "./tabs/ServerTerminalTab";
import "../identity/shared/IdentityWorkspace.css";
import "./ServersWorkspace.css";

type ServerTab =
  | "telemetry"
  | "apps"
  | "inventory"
  | "processes"
  | "files"
  | "terminal"
  | "ops"
  | "security";

export function ServerDetailPage() {
  const { t } = useI18n();
  const { serverId } = useParams<{ serverId: string }>();
  const { user } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const [tab, setTab] = useState<ServerTab>("telemetry");
  const [form, setForm] = useState(false);
  const [enroll, setEnroll] = useState(false);
  const [grantsOpen, setGrantsOpen] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const canWrite = hasPermission(user, "servers.write");
  const canManageGrants = hasPermission(user, "platform.admin");

  useEffect(() => {
    setTab("telemetry");
    setForm(false);
    setEnroll(false);
    setGrantsOpen(false);
    setConfirmDelete(false);
  }, [serverId]);

  const detail = useQuery({
    queryKey: ["server", serverId],
    queryFn: () => serversApi.get(serverId!),
    enabled: Boolean(serverId),
    refetchInterval: 20_000,
    refetchIntervalInBackground: false,
  });

  const remove = useMutation({
    mutationFn: () => serversApi.remove(serverId!),
    onSuccess: () => {
      notify("success", t("servers.deleted"));
      setConfirmDelete(false);
      queryClient.removeQueries({ queryKey: ["server", serverId] });
      queryClient.invalidateQueries({ queryKey: ["servers-list"] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
      navigate("/nodes", { replace: true });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (!serverId) {
    return <NotFound />;
  }

  if (detail.isError && !detail.data) {
    return (
      <div className="workspace-page servers-workspace">
        <LoadError title={t("servers.detail.notFound")} onRetry={() => { void detail.refetch(); }} />
      </div>
    );
  }

  if (!detail.data) {
    return (
      <div className="workspace-page servers-workspace">
        <DetailSkeleton label={t("common.loading")} />
      </div>
    );
  }

  const server = detail.data;
  const online = isOnline(server);
  const tabs: FocusTabItem<ServerTab>[] = [
    { key: "telemetry", label: t("servers.tabs.telemetry") },
    { key: "apps", label: t("servers.tabs.apps") },
    { key: "inventory", label: t("servers.tabs.inventory") },
    { key: "processes", label: t("servers.tabs.processes") },
    { key: "files", label: t("servers.tabs.files") },
    { key: "terminal", label: t("servers.tabs.terminal") },
    { key: "ops", label: t("servers.tabs.ops") },
    { key: "security", label: t("servers.tabs.security") },
  ];

  const menuItems: ActionMenuItem[] = [];
  if (canManageGrants) {
    menuItems.push({
      key: "grants",
      label: t("servers.grants.manage"),
      onSelect: () => setGrantsOpen(true),
    });
  }
  if (canWrite && online) {
    menuItems.push({
      key: "enroll",
      label: t("servers.enroll.create"),
      onSelect: () => setEnroll(true),
    });
  }
  if (canWrite) {
    menuItems.push({
      key: "delete",
      label: t("common.delete"),
      danger: true,
      onSelect: () => setConfirmDelete(true),
    });
  }

  return (
    <div className="workspace-page servers-workspace">
      <Link className="f-button f-button--quiet f-button--small servers-back" to="/nodes">
        <ArrowLeft size={16} aria-hidden="true" />{t("servers.detail.back")}
      </Link>

      <WorkspaceHeading
        title={server.name}
        description={server.hostname ?? server.displayAddress ?? t("servers.notConfigured")}
        status={(
          <div className="workspace-tags">
            <AgentStatusBadge server={server} />
            <ReadOnlyBadge readOnly={server.readOnly} />
            {server.maintenanceMode ? (
              <StatusBadge tone="warning">{t("servers.form.maintenance")}</StatusBadge>
            ) : null}
          </div>
        )}
        actions={
          <>
            {canWrite && !online ? (
              <Button variant="primary" onClick={() => setEnroll(true)}>
                {t("servers.enroll.create")}
              </Button>
            ) : null}
            {canWrite ? (
              <Button variant="secondary" onClick={() => setForm(true)}>
                {t("common.edit")}
              </Button>
            ) : null}
            {menuItems.length > 0 ? (
              <ActionMenu
                label={t("servers.hero.moreActions")}
                ariaLabel={`${server.name} ${t("servers.hero.moreActions")}`}
                items={menuItems}
              />
            ) : null}
          </>
        }
      />

      <ServerHeroStrip server={server} />

      <FocusTabs items={tabs} value={tab} onChange={setTab} ariaLabel={t("servers.title")} />

      {tab === "telemetry" ? <ServerTelemetryTab key={server.id} server={server} /> : null}
      {tab === "apps" ? <ServerAppsTab key={server.id} server={server} /> : null}
      {tab === "inventory" ? <ServerInventoryTab key={server.id} server={server} /> : null}
      {tab === "processes" ? <ServerProcessesTab key={server.id} server={server} /> : null}
      {tab === "files" ? <ServerFilesTab key={server.id} server={server} /> : null}
      {tab === "terminal" ? <ServerTerminalTab key={server.id} server={server} /> : null}
      {tab === "ops" ? <ServerOpsTab key={server.id} server={server} /> : null}
      {tab === "security" ? <ServerSecurityTab key={server.id} server={server} /> : null}

      {form ? (
        <ServerFormDialog
          key={server.id}
          server={server}
          onClose={() => setForm(false)}
          onSaved={() => {
            setForm(false);
            void detail.refetch();
          }}
        />
      ) : null}

      {enroll ? <ServerEnrollDialog key={server.id} server={server} onClose={() => setEnroll(false)} /> : null}
      {grantsOpen ? (
        <NodeGrantsDialog key={server.id} nodeId={server.id} nodeName={server.name} onClose={() => setGrantsOpen(false)} />
      ) : null}

      {confirmDelete ? (
        <ConfirmDialog
          title={t("servers.deleteTitle")}
          message={t("servers.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate()}
          onClose={() => setConfirmDelete(false)}
        />
      ) : null}
    </div>
  );
}

function NotFound() {
  const { t } = useI18n();

  return (
    <div className="workspace-page servers-workspace">
      <div className="f-load-error" role="alert">
        <h2>{t("servers.detail.notFound")}</h2>
        <Link className="f-button f-button--quiet f-button--small" to="/nodes">
          {t("servers.detail.back")}
        </Link>
      </div>
    </div>
  );
}
