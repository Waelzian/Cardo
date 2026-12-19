import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import type { ServerLogSource } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Input } from "@/shared/components/ui/FormControls";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { Select } from "@/shared/components/ui/SelectControl";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useLogStream } from "./useLogStream";

const TAIL_OPTIONS = [100, 200, 500, 1000, 2000, 5000];

type Props = {
  serverId: string;
  source: ServerLogSource;
  target: string;
  title: string;
  embedded?: boolean;
  onClose: () => void;
};

/** 实时日志面板：SSE 缓冲、暂停、过滤、自动滚动与下载。 */
export function LogStreamPanel({ serverId, source, target, title, embedded = false, onClose }: Props) {
  const { t } = useI18n();
  const [tail, setTail] = useState(200);
  const [paused, setPaused] = useState(false);
  const [autoScroll, setAutoScroll] = useState(true);
  const [filter, setFilter] = useState("");
  const { text, status, error, reconnect, clear } = useLogStream({ serverId, source, target, tail, paused });
  const preRef = useRef<HTMLPreElement>(null);

  useEffect(() => {
    const pre = preRef.current;
    if (pre && autoScroll) {
      pre.scrollTop = pre.scrollHeight;
    }
  }, [text, autoScroll]);

  const lines = useMemo(() => text.split("\n").slice(-5000), [text]);
  const rendered = useMemo<ReactNode>(() => {
    const needle = filter.trim().toLowerCase();
    if (!needle) {
      return text;
    }

    return lines.map((line, index) => {
      const lower = line.toLowerCase();
      const parts: ReactNode[] = [];
      let from = 0;
      let at = lower.indexOf(needle);
      let key = 0;

      while (at >= 0) {
        if (at > from) {
          parts.push(line.slice(from, at));
        }
        parts.push(
          <mark className="servers-log-hit" key={key}>
            {line.slice(at, at + needle.length)}
          </mark>,
        );
        key += 1;
        from = at + needle.length;
        at = lower.indexOf(needle, from);
      }

      parts.push(line.slice(from));

      return (
        <span className="servers-log-line" key={index}>
          {parts.length > 0 ? parts : "\u00a0"}
        </span>
      );
    });
  }, [filter, lines, text]);

  const onScroll = () => {
    const pre = preRef.current;
    if (!pre) {
      return;
    }

    setAutoScroll(pre.scrollHeight - pre.scrollTop - pre.clientHeight < 24);
  };

  const tone = status === "live"
    ? "success"
    : status === "failed"
      ? "danger"
      : status === "ended"
        ? "neutral"
        : "warning";
  const stateLabel = status === "live"
    ? t("servers.logs.live")
    : status === "ended"
      ? t("servers.logs.ended")
      : error
        ? t("servers.logs.failed")
        : t("servers.logs.offline");

  const download = () => {
    const name = target.replace(/[^\w.-]+/g, "_").slice(0, 40) || "logs";
    const url = URL.createObjectURL(new Blob([text], { type: "text/plain;charset=utf-8" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = `cardo-${source}-${name}.log`;
    link.click();
    URL.revokeObjectURL(url);
  };

  return (
    <section className={embedded ? "servers-log-embedded" : "servers-log-panel"} aria-label={title}>
      <div className="servers-toolbar">
        {embedded ? null : <h3 className="servers-log-title">{title}</h3>}
        <StatusBadge tone={tone} live={status === "live"}>{stateLabel}</StatusBadge>
        <div className="servers-check-row">
          <span>{t("servers.logs.tail")}</span>
          <Select
            className="servers-log-tail"
            aria-label={t("servers.logs.tail")}
            value={String(tail)}
            onChange={(event) => setTail(Number(event.target.value))}
          >
            {TAIL_OPTIONS.map((value) => (
              <option key={value} value={value}>{value}</option>
            ))}
          </Select>
        </div>
        <Button size="small" variant="quiet" onClick={() => setPaused((value) => !value)}>
          {paused ? t("servers.logs.resume") : t("servers.logs.pause")}
        </Button>
        <Button
          size="small"
          variant="quiet"
          aria-pressed={autoScroll}
          onClick={() => {
            setAutoScroll(true);
            const pre = preRef.current;
            if (pre) {
              pre.scrollTop = pre.scrollHeight;
            }
          }}
        >
          {autoScroll ? t("servers.logs.autoScrollOn") : t("servers.logs.autoScrollOff")}
        </Button>
        <Button size="small" variant="quiet" onClick={clear}>{t("servers.logs.clear")}</Button>
        <Button size="small" variant="quiet" onClick={download} disabled={text.length === 0}>
          {t("servers.logs.download")}
        </Button>
        <Input
          className="servers-log-filter"
          value={filter}
          placeholder={t("servers.logs.filterPlaceholder")}
          aria-label={t("servers.logs.filter")}
          onChange={(event) => setFilter(event.target.value)}
        />
        <span className="servers-toolbar-spacer" />
        {status === "failed" ? (
          <Button size="small" variant="secondary" onClick={reconnect}>{t("common.retry")}</Button>
        ) : null}
        {embedded ? null : (
          <Button size="small" variant="quiet" onClick={onClose}>{t("common.close")}</Button>
        )}
      </div>

      {error ? <p className="servers-note" role="alert">{error}</p> : null}
      {status === "ended" ? <p className="servers-note" role="status">{t("servers.logs.ended")}</p> : null}

      <pre
        className="servers-log-pre servers-log-stream"
        tabIndex={0}
        ref={preRef}
        onScroll={onScroll}
      >
        {text.length === 0 ? t("servers.logs.empty") : rendered}
      </pre>
    </section>
  );
}
