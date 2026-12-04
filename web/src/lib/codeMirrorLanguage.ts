import { LanguageDescription, StreamLanguage } from "@codemirror/language";
import type { Extension } from "@codemirror/state";
import { languages } from "@codemirror/language-data";
import { sql } from "@codemirror/lang-sql";
import { markdown } from "@codemirror/lang-markdown";
import { dockerFile } from "@codemirror/legacy-modes/mode/dockerfile";
import { nginx } from "@codemirror/legacy-modes/mode/nginx";
import { properties } from "@codemirror/legacy-modes/mode/properties";
import { shell } from "@codemirror/legacy-modes/mode/shell";
import { toml } from "@codemirror/legacy-modes/mode/toml";

const cache = new Map<string, Extension[]>();

const stream = (mode: Parameters<typeof StreamLanguage.define>[0]) => [StreamLanguage.define(mode)];

/** 按文件名/扩展名懒加载语言；全部随应用本地打包，不使用 CDN。 */
export async function languageForPath(path: string): Promise<Extension[]> {
  const name = path.split(/[\\/]/).pop() ?? path;
  const lower = name.toLowerCase();
  const cached = cache.get(lower);
  if (cached) {
    return cached;
  }

  let extensions: Extension[] = [];

  if (lower === "dockerfile" || lower.endsWith(".dockerfile")) {
    extensions = stream(dockerFile);
  } else if (lower === "nginx.conf" || lower.includes("nginx")) {
    extensions = stream(nginx);
  } else if (lower.endsWith(".service") || lower.endsWith(".ini") || lower.endsWith(".properties") || lower === ".env") {
    extensions = stream(properties);
  } else if (lower.endsWith(".toml")) {
    extensions = stream(toml);
  } else if (lower.endsWith(".sh") || lower.endsWith(".bash") || lower.endsWith(".zsh")) {
    extensions = stream(shell);
  } else if (lower.endsWith(".sql")) {
    extensions = [sql()];
  } else if (lower.endsWith(".md") || lower.endsWith(".markdown")) {
    extensions = [markdown()];
  } else {
    const description = LanguageDescription.matchFilename(languages, name);
    if (description) {
      try {
        extensions = [await description.load()];
      } catch {
        extensions = [];
      }
    }
  }

  cache.set(lower, extensions);
  return extensions;
}
