import { useQuery } from "@tanstack/react-query";
import { errorMessage, serversApi } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { LoadError } from "@/shared/components/ui/LoadError";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { CommandStatusBadge } from "../ServerBits";
import { actionKey } from "../serverFormat";

/** 命令详情：列表不再携带 Output/Error，展开时单独拉取。 */
export function CommandDetailDialog({ serverId, commandId, onClose }: {
  serverId: string;
  commandId: string;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const command = useQuery({
    queryKey: ["server-command", serverId, commandId],
    queryFn: () => serversApi.command(serverId, commandId),
  });

  const row = command.data;

  return (
    <Modal
      title={t("servers.ops.commandDetail")}
      wide
      tall
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {command.isLoading ? (
        <FormSkeleton label={t("common.loading")} fields={3} columns={1} />
      ) : command.isError || !row ? (
        <LoadError
          title={t("common.loadFailed")}
          message={errorMessage(command.error)}
          onRetry={() => { void command.refetch(); }}
        />
      ) : (
        <div className="servers-command-detail">
          <dl className="f-meta">
            <div><dt>{t("servers.ops.action")}</dt><dd>{t(actionKey(row.action))}</dd></div>
            <div><dt>{t("servers.ops.target")}</dt><dd className="servers-mono">{row.target}</dd></div>
            <div><dt>{t("servers.ops.status")}</dt><dd><CommandStatusBadge status={row.status} /></dd></div>
            <div><dt>{t("servers.ops.requestedAt")}</dt><dd>{formatDateTime(row.requestedAt, lang)}</dd></div>
            <div><dt>{t("servers.ops.requestedBy")}</dt><dd>{row.requestedByName ?? "—"}</dd></div>
            <div><dt>{t("servers.ops.approvedBy")}</dt><dd>{row.approvedByName ?? "—"}</dd></div>
            <div><dt>{t("servers.ops.exitCode")}</dt><dd>{row.exitCode ?? "—"}</dd></div>
            <div><dt>{t("servers.ops.completedAt")}</dt><dd>{row.completedAt ? formatDateTime(row.completedAt, lang) : "—"}</dd></div>
          </dl>

          {row.reason ? <p className="servers-note">{row.reason}</p> : null}

          <h4>{t("servers.ops.output")}</h4>
          <pre className="servers-command-output">{row.output || t("servers.ops.noOutput")}</pre>

          {row.error ? (
            <>
              <h4>{t("servers.ops.error")}</h4>
              <pre className="servers-command-output is-error">{row.error}</pre>
            </>
          ) : null}
        </div>
      )}
    </Modal>
  );
}
