import { Boxes, Container, Database, FileCode, HardDrive, Layers, Network } from "lucide-react";
import type { ReactNode } from "react";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import type { Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { ActionWithReason } from "@/shared/components/ui/ActionWithReason";
import { capabilityUnavailable, supportsCapability } from "../serverCapabilities";
import { FreeformDeployDialog } from "../../apps/freeform/FreeformDeployDialog";
import { ContainerListView } from "../containers/ContainerListView";
import { ImageListView } from "../containers/ImageListView";
import { NetworkListView } from "../containers/NetworkListView";
import { ServerDeploymentsView } from "../containers/ServerDeploymentsView";
import { StackListView } from "../containers/StackListView";
import { VolumeListView } from "../containers/VolumeListView";
import "../containers/containers.css";
import "./ServerAppsTab.css";

type View = "deployments" | "containers" | "images" | "volumes" | "networks" | "stacks";

/** 节点「应用与容器」：容器工作台 + 平台部署的统一入口。 */
export function ServerAppsTab({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const navigate = useNavigate();
  const [view, setView] = useState<View>("deployments");
  const [freeform, setFreeform] = useState(false);
  const canDeploy = hasPermission(user, "apps.deploy");
  const dockerReady = server.agent?.dockerAvailable === true
    && supportsCapability(server, "container-ops");
  const appDeployReason = (() => {
    if (!supportsCapability(server, "app-deploy") && !supportsCapability(server, "process-deploy")) {
      const reason = capabilityUnavailable(t, server, "app-deploy");
      return `${reason.title} · ${reason.description}`;
    }
    if (!dockerReady && !supportsCapability(server, "process-deploy")) {
      const reason = capabilityUnavailable(t, server, "container-ops", "docker_unavailable");
      return `${reason.title} · ${reason.description}`;
    }
    return null;
  })();
  const containerReason = capabilityUnavailable(t, server, "container-ops", "docker_unavailable");

  const views: { key: View; label: string; icon: ReactNode }[] = [
    { key: "deployments", label: t("containers.view.deployments"), icon: <Layers size={14} aria-hidden="true" /> },
    { key: "containers", label: t("containers.view.containers"), icon: <Container size={14} aria-hidden="true" /> },
    { key: "images", label: t("containers.view.images"), icon: <Boxes size={14} aria-hidden="true" /> },
    { key: "volumes", label: t("containers.view.volumes"), icon: <Database size={14} aria-hidden="true" /> },
    { key: "networks", label: t("containers.view.networks"), icon: <Network size={14} aria-hidden="true" /> },
    { key: "stacks", label: t("containers.view.stacks"), icon: <FileCode size={14} aria-hidden="true" /> },
  ];

  return (
    <section className="node-apps">
      <div className="node-apps__head">
        <div>
          <h2>{t("servers.apps.title")}</h2>
          <p>{t("servers.apps.subtitle")}</p>
        </div>
        <div className="containers-head-actions">
          <ActionWithReason reason={appDeployReason}>
            <Button variant="secondary" disabled={!canDeploy} onClick={() => setFreeform(true)}>
              {t("freeform.entry")}
            </Button>
          </ActionWithReason>
          <ActionWithReason reason={appDeployReason}>
            <Button variant="primary" disabled={!canDeploy} onClick={() => navigate(`/apps/store?nodeId=${server.id}`)}>
              {t("servers.apps.deploy")}
            </Button>
          </ActionWithReason>
        </div>
      </div>

      <div className="containers-views" role="tablist" aria-label={t("servers.apps.title")}>
        {views.map((item) => {
          const blocked = item.key !== "deployments" && !dockerReady;
          return (
            <button
              key={item.key}
              type="button"
              role="tab"
              aria-selected={view === item.key}
              disabled={blocked}
              title={blocked
                ? `${containerReason.title} · ${containerReason.description}`
                : undefined}
              className={`containers-view${view === item.key ? " containers-view--active" : ""}`}
              onClick={() => setView(item.key)}
            >
              {item.icon}{item.label}
            </button>
          );
        })}
        {dockerReady ? null : (
          <span className="f-field__hint containers-docker-hint">
            <HardDrive size={13} aria-hidden="true" />{t("containers.dockerUnavailable")}
          </span>
        )}
      </div>

      <div className="containers-panel" role="tabpanel">
        {view === "deployments" ? <ServerDeploymentsView server={server} /> : null}
        {view === "containers" ? <ContainerListView server={server} /> : null}
        {view === "images" ? <ImageListView server={server} /> : null}
        {view === "volumes" ? <VolumeListView server={server} /> : null}
        {view === "networks" ? <NetworkListView server={server} /> : null}
        {view === "stacks" ? <StackListView server={server} /> : null}
      </div>

      {freeform ? (
        <FreeformDeployDialog defaultNodeId={server.id} onClose={() => setFreeform(false)} />
      ) : null}
    </section>
  );
}
