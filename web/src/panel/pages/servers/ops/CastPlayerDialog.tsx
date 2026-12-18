import { useEffect, useRef, useState } from "react";
import { serversApi } from "@/panel/api";
import type { TerminalSession } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { applyCastLine, CastPlayer, type CastDocument } from "./CastPlayer";

type StreamState = {
  version: number;
  width: number;
  height: number;
  duration: number;
  complete: boolean;
  loading: boolean;
  error: string | null;
};

const INITIAL: StreamState = {
  version: 0,
  width: 120,
  height: 32,
  duration: 0,
  complete: false,
  loading: true,
  error: null,
};

async function responseError(response: Response): Promise<string> {
  let message = `${response.status} ${response.statusText}`.trim();
  try {
    const body = await response.json() as { message?: string; code?: string };
    message = body.message ?? body.code ?? message;
  } catch {
    // 非 JSON 错误体。
  }
  return message;
}

/** 录制回放：fetch 流式读取，边下边解析，避免整文件入内存。 */
export function CastPlayerDialog({ serverId, session, onClose }: {
  serverId: string;
  session: TerminalSession;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const [state, setState] = useState<StreamState>(INITIAL);
  const documentRef = useRef<CastDocument | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    const document: CastDocument = { width: 120, height: 32, events: [], duration: 0 };
    documentRef.current = document;
    setState({ ...INITIAL });
    let version = 0;
    let lastPush = 0;

    const publish = (complete: boolean, error: string | null) => {
      version += 1;
      setState({
        version,
        width: document.width,
        height: document.height,
        duration: document.duration,
        complete,
        loading: false,
        error,
      });
    };

    void (async () => {
      try {
        const response = await fetch(serversApi.recordingUrl(serverId, session.id), {
          credentials: "same-origin",
          headers: { "X-Requested-With": "cardo-console" },
          signal: controller.signal,
        });

        if (response.status === 401) {
          controller.abort();
          const returnUrl = encodeURIComponent(`${window.location.pathname}${window.location.search}`);
          window.location.assign(`/login?returnUrl=${returnUrl}&expired=1`);
          return;
        }

        if (!response.ok || !response.body) {
          throw new Error(await responseError(response));
        }

        const reader = response.body
          .pipeThrough(new TextDecoderStream())
          .getReader();

        let buffer = "";

        for (;;) {
          const { value, done } = await reader.read();
          if (done) {
            break;
          }

          buffer += value;
          let index = buffer.indexOf("\n");

          while (index >= 0) {
            const line = buffer.slice(0, index).trim();
            buffer = buffer.slice(index + 1);
            if (line) {
              applyCastLine(line, document);
            }
            index = buffer.indexOf("\n");
          }

          const now = performance.now();
          if (now - lastPush > 120) {
            lastPush = now;
            publish(false, null);
          }
        }

        if (buffer.trim()) {
          applyCastLine(buffer.trim(), document);
        }

        publish(true, null);
      } catch (error) {
        if (controller.signal.aborted) {
          return;
        }

        publish(false, error instanceof Error ? error.message : String(error));
      }
    })();

    return () => controller.abort();
  }, [serverId, session.id]);

  const document = documentRef.current;
  const events = document?.events ?? [];

  return (
    <Modal
      title={`${t("servers.ops.playTitle")} · ${formatDateTime(session.openedAt, lang)}`}
      xl
      tall
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {state.loading && events.length === 0 ? (
        <FormSkeleton label={t("servers.ops.recordingLoading")} fields={2} columns={1} />
      ) : state.error ? (
        <div className="f-load-error" role="alert">
          <h2>{t("servers.ops.recordingFailed")}</h2>
          <p>{t("servers.ops.noRecording")}</p>
          <p className="servers-mono">{state.error}</p>
        </div>
      ) : events.length === 0 ? (
        <p className="servers-note">{t("servers.ops.noRecording")}</p>
      ) : (
        <CastPlayer
          width={state.width}
          height={state.height}
          events={events}
          version={state.version}
          complete={state.complete}
        />
      )}
    </Modal>
  );
}
