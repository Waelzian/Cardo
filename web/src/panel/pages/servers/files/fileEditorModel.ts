import type { ServerFileContent } from "@/shared/api/types";

/** 按原始文件的换行与 BOM 约定编码编辑后的文本。 */
export function encodeFileContent(value: string, source: ServerFileContent): string {
  let output = value;
  if (source.crlf) {
    output = output.replace(/\r?\n/g, "\r\n");
  }

  if (source.hasBom && !output.startsWith("\uFEFF")) {
    output = "\uFEFF" + output;
  }

  return output;
}
