import { useMemo } from "react";

/** 服务端字段错误、插件级错误与需要处理的插件集合。 */
export function usePluginEditorErrors({
  serverErrors,
  jsonErrors,
  consumerIssues,
  unavailable,
  dismissed,
}: {
  serverErrors?: Record<string, string[]> | null;
  jsonErrors: Record<string, string | null>;
  consumerIssues: string[];
  unavailable?: Record<string, unknown>;
  dismissed: Set<string>;
}) {
  const serverFieldErrors = useMemo(() => {
    const errors: Record<string, string> = {};

    for (const [key, messages] of Object.entries(serverErrors ?? {})) {
      const plugin = key.slice(0, key.indexOf("."));

      if (key.includes(".") && messages[0] && !dismissed.has(plugin)) {
        errors[key] = messages[0];
      }
    }

    return errors;
  }, [serverErrors, dismissed]);

  const pluginErrors = useMemo(() => {
    const errors: Record<string, string> = {};

    for (const [key, messages] of Object.entries(serverErrors ?? {})) {
      if (!key.includes(".") && messages[0] && !dismissed.has(key)) {
        errors[key] = messages[0];
      }
    }

    return errors;
  }, [serverErrors, dismissed]);

  const errorNames = useMemo(
    () => new Set(
      Object.entries(jsonErrors)
        .filter(([, message]) => Boolean(message))
        .map(([key]) => key.split("::")[0]),
    ),
    [jsonErrors],
  );

  const hasErrors = useMemo(
    () => consumerIssues.length > 0 || errorNames.size > 0,
    [consumerIssues, errorNames],
  );

  const attention = useMemo(() => {
    const names = new Set<string>(consumerIssues);

    for (const name of errorNames) {
      names.add(name);
    }

    for (const name of Object.keys(unavailable ?? {})) {
      names.add(name);
    }

    return names;
  }, [consumerIssues, errorNames, unavailable]);

  return { serverFieldErrors, pluginErrors, errorNames, hasErrors, attention };
}
