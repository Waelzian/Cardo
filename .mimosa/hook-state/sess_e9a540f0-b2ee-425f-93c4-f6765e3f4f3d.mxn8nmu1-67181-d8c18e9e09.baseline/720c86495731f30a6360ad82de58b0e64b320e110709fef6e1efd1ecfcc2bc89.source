export type SummaryPart = {
  label: string;
  value: string;
};

/** 折叠态摘要：取前几个已填的标量字段，帮助识别这块积木在做什么。 */
export function summarizePlugin(
  value: Record<string, unknown>,
  labelOf: (field: string) => string,
  limit = 2,
): SummaryPart[] {
  const parts: SummaryPart[] = [];

  for (const [field, raw] of Object.entries(value)) {
    if (raw === undefined || raw === null || raw === "" || raw === false) {
      continue;
    }

    if (typeof raw === "object") {
      continue;
    }

    const text = raw === true ? "" : String(raw);

    parts.push({
      label: labelOf(field),
      value: text.length > 18 ? `${text.slice(0, 17)}…` : text,
    });

    if (parts.length >= limit) {
      break;
    }
  }

  return parts;
}
