import { useQuery } from "@tanstack/react-query";
import { serversContainersApi } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { DetailSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
import { Modal } from "@/shared/components/ui/Modal";
import { formatBytes, formatPercent } from "../serverFormat";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { UseExposures } from "./UseExposures";
import "../../apps/AppStoreWorkspace.css";

/** 容器详情：Inspect 全量视图 + 5s 资源快照 + 关联网关路由。 */
export function ContainerDetailModal({ serverId, containerId, onClose }: {
  serverId: string;
  containerId: string;
  onClose: () => void;
}) {
  const { t } = useI18n();

  const detail = useQuery({
    queryKey: ["container-detail", serverId, containerId],
    queryFn: () => serversContainersApi.containers.inspect(serverId, containerId),
    refetchInterval: 15_000,
  });

  const stats = useQuery({
    queryKey: ["container-stats", serverId, containerId],
    queryFn: () => serversContainersApi.containers.stats(serverId, containerId),
    refetchInterval: 5_000,
    enabled: detail.data?.state === "running",
  });

  return (
    <Modal
      title={detail.data?.name ?? t("containers.detail.title")}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {!detail.data ? (
        <DetailSkeleton label={t("common.loading")} />
      ) : (
        <div className="f-stack containers-detail">
          <dl className="apps-meta">
            <div><dt>{t("containers.state")}</dt><dd>
              <StatusBadge tone={detail.data.state === "running" ? "success" : "neutral"}>{detail.data.state}</StatusBadge>
              {detail.data.health ? (
                <StatusBadge tone={detail.data.health === "healthy" ? "success" : detail.data.health === "unhealthy" ? "danger" : "neutral"}>
                  {detail.data.health}
                </StatusBadge>
              ) : null}
            </dd></div>
            <div><dt>{t("containers.detail.image")}</dt><dd className="mono">{detail.data.image}</dd></div>
            <div><dt>{t("containers.detail.command")}</dt><dd className="mono">{detail.data.command || "—"}</dd></div>
            <div><dt>{t("containers.detail.restarts")}</dt><dd className="mono">{detail.data.restartCount}</dd></div>
            <div><dt>{t("containers.detail.exitCode")}</dt><dd className="mono">{detail.data.exitCode}</dd></div>
            <div><dt>{t("containers.detail.restartPolicy")}</dt><dd className="mono">{detail.data.restartPolicy || "—"}</dd></div>
            <div><dt>{t("containers.detail.networkMode")}</dt><dd className="mono">{detail.data.networkMode || "—"}</dd></div>
            <div><dt>{t("containers.detail.memoryLimit")}</dt><dd className="mono">{detail.data.memoryLimit ? formatBytes(detail.data.memoryLimit) : "—"}</dd></div>
            <div><dt>{t("containers.detail.networks")}</dt><dd className="mono">{detail.data.networks.join(", ") || "—"}</dd></div>
            <div><dt>{t("containers.detail.logPath")}</dt><dd className="mono">{detail.data.logPath || "—"}</dd></div>
          </dl>

          {stats.data ? (
            <section className="apps-section" aria-labelledby="container-stats">
              <h2 id="container-stats">{t("containers.detail.stats")}</h2>
              <dl className="apps-meta">
                <div><dt>CPU</dt><dd className="mono">{formatPercent(stats.data.cpuPercent)}</dd></div>
                <div><dt>{t("containers.detail.memory")}</dt><dd className="mono">
                  {formatBytes(stats.data.memoryUsage)} / {stats.data.memoryLimit > 0 ? formatBytes(stats.data.memoryLimit) : "—"}
                </dd></div>
                <div><dt>{t("containers.detail.network")}</dt><dd className="mono">
                  ↓ {formatBytes(stats.data.networkRx)} · ↑ {formatBytes(stats.data.networkTx)}
                </dd></div>
                <div><dt>{t("containers.detail.blockIo")}</dt><dd className="mono">
                  R {formatBytes(stats.data.blockRead)} · W {formatBytes(stats.data.blockWrite)}
                </dd></div>
                <div><dt>PID</dt><dd className="mono">{stats.data.pids}</dd></div>
              </dl>
            </section>
          ) : null}

          <section className="apps-section" aria-labelledby="container-ports">
            <h2 id="container-ports">{t("containers.ports")}</h2>
            <p className="mono">
              {detail.data.ports.length === 0 ? "—" : detail.data.ports
                .map((port) => `${port.hostIp || "0.0.0.0"}:${port.hostPort}→${port.containerPort}/${port.protocol}`)
                .join(" · ")}
            </p>
          </section>

          <section className="apps-section" aria-labelledby="container-mounts">
            <h2 id="container-mounts">{t("containers.detail.mounts")}</h2>
            {detail.data.mounts.length === 0 ? <p className="f-field__hint">—</p> : (
              <ul className="containers-mounts">
                {detail.data.mounts.map((mount) => (
                  <li key={`${mount.destination}-${mount.source}`} className="mono">
                    {mount.source} → {mount.destination}
                    {mount.readOnly ? " (ro)" : ""}
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section className="apps-section" aria-labelledby="container-env">
            <h2 id="container-env">{t("containers.detail.env")}</h2>
            <pre className="servers-log-pre containers-env" tabIndex={0}>
              {detail.data.env.length === 0 ? "—" : detail.data.env.join("\n")}
            </pre>
          </section>

          <section className="apps-section" aria-labelledby="container-exposures">
            <h2 id="container-exposures">{t("expose.relatedTitle")}</h2>
            <UseExposures sourceType="container" sourceId={containerId} canManage={false} />
            <p className="f-field__hint">{t("expose.containerHint")}</p>
          </section>
        </div>
      )}
    </Modal>
  );
}
