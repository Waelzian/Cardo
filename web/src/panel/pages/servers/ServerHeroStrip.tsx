import type { Server } from "@/shared/api/types";
import { Tag } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatBytes } from "./serverFormat";

export function ServerHeroStrip({ server }: { server: Server }) {
  const { t } = useI18n();
  const agent = server.agent;

  const ips = [
    server.privateIp ? { label: t("servers.network.scope.lan"), value: server.privateIp } : null,
    server.publicIp ? { label: t("servers.network.scope.public"), value: server.publicIp } : null,
    server.tunnelIp ? { label: t("servers.network.scope.tunnel"), value: server.tunnelIp } : null,
  ].filter((item): item is { label: string; value: string } => item !== null);

  const visibleTags = server.tags.slice(0, 3);
  const extraTagCount = server.tags.length - visibleTags.length;

  return (
    <div className="servers-hero-strip" aria-label={t("servers.telemetry.specs")}>
      <div className="servers-hero-strip__item">
        <span className="servers-hero-strip__label">{t("servers.table.address")}</span>
        <span className="servers-hero-strip__value servers-mono">
          {ips.length > 0
            ? ips.map((item) => (
              <span key={`${item.label}-${item.value}`} className="servers-hero-ip">
                <small>{item.label}</small> {item.value}
              </span>
            ))
            : <span className="servers-empty-hint">{t("servers.notConfigured")}</span>}
        </span>
      </div>

      <div className="servers-hero-strip__item">
        <span className="servers-hero-strip__label">{t("servers.telemetry.os")}</span>
        <span className="servers-hero-strip__value">
          {agent?.os ? `${agent.os} / ${agent.arch ?? "—"}` : "—"}
        </span>
      </div>

      <div className="servers-hero-strip__item">
        <span className="servers-hero-strip__label">{t("servers.hero.hardware")}</span>
        <span className="servers-hero-strip__value servers-mono">
          {agent?.cpuCores ? `${agent.cpuCores}c` : "—"}
          {" · "}
          {formatBytes(agent?.memoryTotalBytes)}
        </span>
      </div>

      <div className="servers-hero-strip__item">
        <span className="servers-hero-strip__label">{t("servers.hero.agent")}</span>
        <span className="servers-hero-strip__value servers-mono">
          {agent?.agentVersion ? `v${agent.agentVersion}` : "—"}
        </span>
      </div>

      <div className="servers-hero-strip__item">
        <span className="servers-hero-strip__label">{t("servers.runtime.docker")}</span>
        <span className="servers-hero-strip__value">
          {agent?.dockerAvailable
            ? `${agent.dockerVersion ?? "—"}`
            : t("servers.runtime.dockerUnavailable")}
        </span>
      </div>

      {server.tags.length > 0 ? (
        <div className="servers-hero-strip__item servers-hero-strip__tags">
          {visibleTags.map((tag) => <Tag key={tag}>{tag}</Tag>)}
          {extraTagCount > 0 ? (
            <Tag title={server.tags.join(", ")}>+{extraTagCount}</Tag>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}
