import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";
import { errorMessage, serversApi } from "@/api";
import type { TerminalSession } from "@/api/types";
import { Button } from "@/components/ui/Button";
import { FormSkeleton } from "@/components/ui/Feedback";
import { Modal } from "@/components/ui/Modal";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { CastPlayer, parseCast } from "./CastPlayer";

export function CastPlayerDialog({ serverId, session, onClose }: {
  serverId: string;
  session: TerminalSession;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const recording = useQuery({
    queryKey: ["server-recording", serverId, session.id],
    queryFn: () => serversApi.recordingText(serverId, session.id),
  });

  const document = useMemo(
    () => (recording.data ? parseCast(recording.data) : null),
    [recording.data],
  );

  return (
    <Modal
      title={`${t("servers.ops.playTitle")} · ${formatDateTime(session.openedAt, lang)}`}
      xl
      tall
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {recording.isLoading ? <FormSkeleton label={t("servers.ops.recordingLoading")} fields={2} columns={1} />
        : recording.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("servers.ops.recordingFailed")}</h2>
            <p>{t("servers.ops.noRecording")}</p>
            <p className="servers-mono">{errorMessage(recording.error)}</p>
          </div>
        ) : !document || document.events.length === 0 ? (
          <p className="servers-note">{t("servers.ops.noRecording")}</p>
        ) : (
          <CastPlayer document={document} />
        )}
    </Modal>
  );
}
