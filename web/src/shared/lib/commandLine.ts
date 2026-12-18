/** 按空白拆分命令参数，支持单/双引号与反斜杠转义，避免把带空格的参数拆坏。 */
export function splitCommandLine(text: string, splitComma = false): string[] {
  const result: string[] = [];
  let current = "";
  let quote: "'" | "\"" | null = null;
  let escaped = false;
  let active = false;

  for (const char of text) {
    if (escaped) {
      current += char;
      escaped = false;
      active = true;
      continue;
    }

    if (char === "\\") {
      escaped = true;
      active = true;
      continue;
    }

    if (quote) {
      if (char === quote) {
        quote = null;
      } else {
        current += char;
      }
      active = true;
      continue;
    }

    if (char === "'" || char === "\"") {
      quote = char;
      active = true;
      continue;
    }

    if (/\s/.test(char) || (splitComma && char === ",")) {
      if (active) {
        result.push(current);
        current = "";
        active = false;
      }
      continue;
    }

    current += char;
    active = true;
  }

  if (active) {
    result.push(current);
  }

  return result;
}
