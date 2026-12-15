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
