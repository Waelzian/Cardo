const MAX_CHARS = 1_000_000;
const MAX_LINES = 5_000;

export const SSE_BLOCK_SEPARATOR = /\r?\n\r?\n/;

export function trimBuffer(value: string): string {
  let text = value;

  if (text.length > MAX_CHARS) {
    text = text.slice(text.length - MAX_CHARS);
  }

  const lines = text.split("\n");
  if (lines.length > MAX_LINES) {
    text = lines.slice(-MAX_LINES).join("\n");
  }

  return text;
}

export function decodeBase64(value: string): Uint8Array {
  const binary = atob(value);
  const bytes = new Uint8Array(binary.length);

  for (let index = 0; index < binary.length; index += 1) {
    bytes[index] = binary.charCodeAt(index);
  }

  return bytes;
}

/** 解析一个 SSE 事件块；忽略注释与无 data 的心跳/retry 块。 */
export function parseSseBlock(block: string): { event: string; data: string } | null {
  let event = "message";
  const dataLines: string[] = [];

  for (const raw of block.split("\n")) {
    const line = raw.endsWith("\r") ? raw.slice(0, -1) : raw;
    if (!line || line.startsWith(":")) {
      continue;
    }
    if (line.startsWith("event:")) {
      event = line.slice(6).trim();
    } else if (line.startsWith("data:")) {
      dataLines.push(line.slice(5).replace(/^ /, ""));
    }
  }

  if (dataLines.length === 0) {
    return null;
  }

  return { event, data: dataLines.join("\n") };
}
