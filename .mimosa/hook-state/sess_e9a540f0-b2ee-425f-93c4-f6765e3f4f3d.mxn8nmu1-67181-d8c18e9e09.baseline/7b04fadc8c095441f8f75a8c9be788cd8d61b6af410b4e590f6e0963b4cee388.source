import "@xterm/xterm/css/xterm.css";
import { FitAddon } from "@xterm/addon-fit";
import { Terminal } from "@xterm/xterm";
import { useEffect, useRef, useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type CastEvent = { time: number; data: string };
export type CastDocument = { width: number; height: number; events: CastEvent[]; duration: number };

/** 解析单行 asciicast v2；头部更新尺寸，`o` 事件追加输出。 */
export function applyCastLine(line: string, document: CastDocument): boolean {
  let parsed: unknown;

  try {
    parsed = JSON.parse(line);
  } catch {
    return false;
  }

  if (Array.isArray(parsed)) {
    const [time, kind, data] = parsed;
    if (typeof time === "number" && kind === "o" && typeof data === "string") {
      document.events.push({ time, data });
      document.duration = time;
      return true;
    }
    return false;
  }

  if (parsed && typeof parsed === "object") {
    const header = parsed as { version?: number; width?: number; height?: number };
    if (typeof header.version === "number") {
      document.width = header.width ?? document.width;
      document.height = header.height ?? document.height;
      return true;
    }
  }

  return false;
}

export function parseCast(text: string): CastDocument {
  const document: CastDocument = { width: 120, height: 32, events: [], duration: 0 };

  for (const line of text.split(/\r?\n/)) {
    if (line.trim()) {
      applyCastLine(line, document);
    }
  }

  return document;
}

const THEME = {
  background: "#131923",
  foreground: "#e8f2fa",
  cursor: "#131923",
  selectionBackground: "#3d4b5c",
};

function clock(seconds: number): string {
  const total = Math.max(0, Math.floor(seconds));
  const minutes = Math.floor(total / 60);
  const rest = total % 60;
  return `${String(minutes).padStart(2, "0")}:${String(rest).padStart(2, "0")}`;
}

/**
 * 流式回放：录制边下载边解析，事件数组持续增长。
 * `complete=false` 时播放到当前末尾会等待新数据，而不是判定播放结束。
 */
export function CastPlayer({ width, height, events, complete }: {
  width: number;
  height: number;
  events: CastEvent[];
  complete: boolean;
}) {
  const { t } = useI18n();
  const hostRef = useRef<HTMLDivElement>(null);
  const terminalRef = useRef<Terminal | null>(null);
  const indexRef = useRef(0);
  const timeRef = useRef(0);
  const frameRef = useRef(0);
  const lastTickRef = useRef(0);
  const speedRef = useRef(1);
  const finishedRef = useRef(false);
  const eventsRef = useRef(events);
  const completeRef = useRef(complete);
  const durationRef = useRef(0);

  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState(1);
  const [current, setCurrent] = useState(0);

  eventsRef.current = events;
  completeRef.current = complete;
  durationRef.current = events.length > 0 ? events[events.length - 1].time : 0;

  useEffect(() => {
    speedRef.current = speed;
  }, [speed]);

  useEffect(() => {
    const host = hostRef.current;
    if (!host) {
      return;
    }

    const term = new Terminal({
      cols: width,
      rows: height,
      disableStdin: true,
      cursorBlink: false,
      fontSize: 13,
      fontFamily: '"Geist Mono", ui-monospace, "SFMono-Regular", Consolas, monospace',
      scrollback: 5000,
      theme: THEME,
    });
    const fit = new FitAddon();
    term.loadAddon(fit);
    term.open(host);
    try {
      fit.fit();
    } catch {
      // 宿主尚未布局完成。
    }
    terminalRef.current = term;

    const observer = new ResizeObserver(() => {
      try {
        fit.fit();
      } catch {
        // 忽略布局抖动。
      }
    });
    observer.observe(host);

    return () => {
      observer.disconnect();
      window.cancelAnimationFrame(frameRef.current);
      term.dispose();
      terminalRef.current = null;
    };
  }, [width, height]);

  function flushTo(limit: number): void {
    const term = terminalRef.current;
    if (!term) {
      return;
    }

    const list = eventsRef.current;
    let buffer = "";
    while (indexRef.current < list.length) {
      const event = list[indexRef.current];
      if (event.time > limit) {
        break;
      }
      buffer += event.data;
      indexRef.current += 1;
    }

    if (buffer) {
      term.write(buffer);
    }
  }

  function seek(value: number): void {
    const term = terminalRef.current;
    if (!term) {
      return;
    }

    window.cancelAnimationFrame(frameRef.current);
    term.reset();
    indexRef.current = 0;
    timeRef.current = value;
    finishedRef.current = false;
    flushTo(value);
    setCurrent(value);
    if (playing) {
      lastTickRef.current = 0;
      frameRef.current = window.requestAnimationFrame(tick);
    }
  }

  function tick(now: number): void {
    const delta = lastTickRef.current === 0 ? 0 : (now - lastTickRef.current) / 1000;
    lastTickRef.current = now;
    timeRef.current += delta * speedRef.current;
    flushTo(timeRef.current);

    const duration = durationRef.current;

    if (timeRef.current >= duration && indexRef.current >= eventsRef.current.length) {
      if (!completeRef.current) {
        // 仍在下载：停在当前末尾，等待新事件。
        setCurrent(duration);
        frameRef.current = window.requestAnimationFrame(tick);
        return;
      }

      timeRef.current = duration;
      setCurrent(duration);
      setPlaying(false);
      finishedRef.current = true;
      lastTickRef.current = 0;
      return;
    }

    setCurrent(Math.min(timeRef.current, duration));
    frameRef.current = window.requestAnimationFrame(tick);
  }

  function toggle(): void {
    if (playing) {
      window.cancelAnimationFrame(frameRef.current);
      lastTickRef.current = 0;
      setPlaying(false);
      return;
    }

    if (finishedRef.current) {
      seek(0);
    }

    lastTickRef.current = 0;
    setPlaying(true);
    frameRef.current = window.requestAnimationFrame(tick);
  }

  const duration = durationRef.current;

  return (
    <div className="servers-terminal-shell">
      <div className="servers-terminal-host" ref={hostRef} />
      <div className="servers-cast-controls">
        <Button size="small" variant="primary" onClick={toggle}>
          {playing ? t("servers.ops.pause") : t("servers.ops.resume")}
        </Button>
        <input
          type="range"
          min={0}
          max={Math.max(duration, 0.1)}
          step={0.1}
          value={Math.min(current, duration)}
          aria-label={t("servers.ops.progress")}
          onChange={(event) => seek(Number(event.target.value))}
        />
        <span className="servers-cast-time">{clock(current)} / {clock(duration)}</span>
        <span className="servers-cast-time">
          {[1, 2, 4].map((value) => (
            <Button
              key={value}
              size="small"
              variant={speed === value ? "secondary" : "quiet"}
              onClick={() => setSpeed(value)}
            >
              {value}x
            </Button>
          ))}
        </span>
        <span className="servers-cast-time" role="status">
          {playing ? t("servers.ops.playing") : t("servers.ops.paused")}
        </span>
      </div>
    </div>
  );
}
