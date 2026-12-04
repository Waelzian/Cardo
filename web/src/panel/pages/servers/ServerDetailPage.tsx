import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { errorMessage, serversApi } from "@/panel/api";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { FocusTabs, type FocusTabItem } from "@/shared/components/ui/FocusTabs";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { AgentStatusBadge, ReadOnlyBadge } from "./ServerBits";
import { ServerEnrollDialog } from "./ServerEnrollDialog";
import { ServerFormDialog } from "./ServerFormDialog";
import { ServerFilesTab } from "./tabs/ServerFilesTab";
import { ServerInventoryTab } from "./tabs/ServerInventoryTab";
import { ServerOpsTab } from "./tabs/ServerOpsTab";
import { ServerSecurityTab } from "./tabs/ServerSecurityTab";
import { ServerTelemetryTab } from "./tabs/ServerTelemetryTab";
import { ServerTerminalTab } from "./tabs/ServerTerminalTab";
import "../identity/shared/IdentityWorkspace.css";
import "./ServersWorkspace.css";

type ServerTab = "telemetry" | "inventory" | "files" | "terminal" | "ops" | "security";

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
  const [confirmDelete, setConfirmDelete] = useState(false);
  const canWrite = hasPermission(user, "servers.write");

  const detail = useQuery({
    queryKey: ["server", serverId],
    queryFn: () => serversApi.get(serverId!),
    enabled: Boolean(serverId),
    refetchInterval: 20_000,
  });

  const remove = useMutation({
    mutationFn: () => serversApi.remove(serverId!),
    onSuccess: () => {
      notify("success", t("servers.deleted"));
      setConfirmDelete(false);
      queryClient.removeQueries({ queryKey: ["server", serverId] });
      queryClient.invalidateQueries({ queryKey: ["servers-list"] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
      navigate("/servers", { replace: true });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (!serverId) {
    return <NotFound />;
  }

  if (detail.isError) {
    return (
      <div className="identity-workspace servers-workspace">
        <div className="f-load-error" role="alert">
          <h2>{t("servers.detail.notFound")}</h2>
          <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
        </div>
      </div>
    );
  }

  if (!detail.data) {
    return (
      <div className="identity-workspace servers-workspace">
        <DetailSkeleton label={t("common.loading")} />
      </div>
    );
  }

  const server = detail.data;
  const tabs: FocusTabItem<ServerTab>[] = [
    { key: "telemetry", label: t("servers.tabs.telemetry") },
    { key: "inventory", label: t("servers.tabs.inventory") },
    { key: "files", label: t("servers.tabs.files") },
    { key: "terminal", label: t("servers.tabs.terminal") },
    { key: "ops", label: t("servers.tabs.ops") },
    { key: "security", label: t("servers.tabs.security") },
  ];

  return (
    <div className="identity-workspace servers-workspace">
      <Link className="f-button f-button--quiet f-button--small servers-back" to="/servers">
        <ArrowLeft size={16} aria-hidden="true" />{t("servers.detail.back")}
      </Link>

      <WorkspaceHeading
        title={server.name}
        description={(
          <>
            {server.hostname ?? server.displayAddress ?? t("servers.notConfigured")}
            {" · "}
            {t("servers.runtime.docker")}: {server.agent?.dockerAvailable
              ? `${server.agent.dockerVersion ?? "—"} (${server.agent.dockerOs ?? "—"})`
              : t("servers.runtime.dockerUnavailable")}
          </>
        )}
        status={(
          <div className="identity-tags">
            <AgentStatusBadge server={server} />
            <ReadOnlyBadge readOnly={server.readOnly} />
            {server.maintenanceMode && (
              <span className="f-status-badge f-status-badge--warning">{t("servers.form.maintenance")}</span>
            )}
          </div>
        )}
        actions={canWrite ? (
          <>
            <Button size="small" variant="quiet" onClick={() => setForm(true)}>{t("common.edit")}</Button>
            <Button size="small" variant="primary" onClick={() => setEnroll(true)}>
              {t("servers.enroll.create")}
            </Button>
            <Button size="small" variant="danger" onClick={() => setConfirmDelete(true)}>
              {t("common.delete")}
            </Button>
          </>
        ) : null}
      />

      <FocusTabs items={tabs} value={tab} onChange={setTab} ariaLabel={t("servers.title")} />

      {tab === "telemetry" ? <ServerTelemetryTab server={server} /> : null}
      {tab === "inventory" ? <ServerInventoryTab server={server} /> : null}
      {tab === "files" ? <ServerFilesTab server={server} /> : null}
      {tab === "terminal" ? <ServerTerminalTab server={server} /> : null}
      {tab === "ops" ? <ServerOpsTab server={server} /> : null}
      {tab === "security" ? <ServerSecurityTab server={server} /> : null}

      {form ? (
        <ServerFormDialog
          server={server}
          onClose={() => setForm(false)}
          onSaved={() => {
            setForm(false);
            void detail.refetch();
          }}
        />
      ) : null}

      {enroll ? <ServerEnrollDialog server={server} onClose={() => setEnroll(false)} /> : null}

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
    <div className="identity-workspace servers-workspace">
      <div className="f-load-error" role="alert">
        <h2>{t("servers.detail.notFound")}</h2>
        <Link className="f-button f-button--quiet f-button--small" to="/servers">
          {t("servers.detail.back")}
        </Link>
      </div>
    </div>
  );
}
