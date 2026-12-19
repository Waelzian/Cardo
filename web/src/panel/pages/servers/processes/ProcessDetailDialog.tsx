import { ShieldAlert } from "lucide-react";
import type { ProcessGroup } from "./processModel";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge, Tag } from "@/shared/components/ui/Feedback";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { processStateLabel } from "../containers/containerFormat";
import { formatBytes } from "../serverFormat";

export function ProcessDetailDialog({
  group,
  canOperate,
  onSignal,
  onClose,
}: {
  group: ProcessGroup;
  canOperate: boolean;
  onSignal: (process: ProcessGroup["processes"][number]) => void;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <Modal
      title={group.name}
      description={t("servers.processes.detailSubtitle", { name: group.name, count: group.count })}
      wide
      tall
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="process-detail">
        <dl className="f-meta">
          <div><dt>{t("servers.processes.summaryGroups")}</dt><dd>{group.count}</dd></div>
          <div><dt>{t("servers.processes.cpu")}</dt><dd className="mono">{group.cpuPercent.toFixed(1)}%</dd></div>
          <div><dt>{t("servers.processes.memory")}</dt><dd className="mono">{formatBytes(group.memoryBytes)}</dd></div>
          <div><dt>{t("servers.processes.state")}</dt><dd>{processStateLabel(group.state, lang)}</dd></div>
          <div><dt>{t("servers.processes.user")}</dt><dd>{group.users.join(", ") || "—"}</dd></div>
          <div><dt>{t("servers.processes.ports")}</dt><dd>{group.ports.length}</dd></div>
        </dl>

        <section>
          <h3>{t("servers.processes.detailPorts")}</h3>
          {group.ports.length === 0 ? (
            <p className="f-field__hint">{t("servers.processes.detailNoPorts")}</p>
          ) : (
            <div className="process-port-chips">
              {group.ports.map((port) => (
                <Tag key={`${port.protocol}-${port.localAddress}-${port.port}-${port.pid}`} mono tone="info">
                  {port.protocol.toUpperCase()} {port.localAddress || "*"}:{port.port}
                </Tag>
              ))}
            </div>
          )}
        </section>

        <section>
          <h3>{t("servers.processes.detailMembers")}</h3>
          <ul className="process-detail-list">
            {group.processes.map((process) => (
              <li key={process.pid}>
                <div className="process-detail-list__head">
                  <span className="process-detail-list__identity">
                    <strong className="mono">PID {process.pid}</strong>
                    <span>{process.user || "—"}</span>
                    <StatusBadge tone={process.state.trim().toUpperCase().startsWith("Z") ? "danger" : "neutral"}>
                      {processStateLabel(process.state, lang)}
                    </StatusBadge>
                  </span>
                  <span className="process-detail-list__metrics mono">
                    {process.cpuPercent.toFixed(1)}% · {formatBytes(process.memoryBytes)}
                  </span>
                  {canOperate && process.pid > 1 ? (
                    <Button size="small" variant="quiet" onClick={() => onSignal(process)}>
                      <ShieldAlert size={14} aria-hidden="true" />
                      {t("servers.processes.signalAction")}
                    </Button>
                  ) : null}
                </div>
                <div className="process-command">
                  <span>{t("servers.processes.detailCommand")}</span>
                  <pre>{process.command || "—"}</pre>
                </div>
              </li>
            ))}
          </ul>
        </section>
      </div>
    </Modal>
  );
}
