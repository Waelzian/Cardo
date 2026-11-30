import { useEffect, useState } from "react";
import type { SecretClearApi } from "./pluginWorkbenchContext";

/** 显式清除密钥的本地状态；变更后上抛给表单保存。 */
export function usePluginSecretClear(
  onClearSecretsChange?: (paths: string[]) => void,
) {
  const [clearedSecrets, setClearedSecrets] = useState<Record<string, unknown>>({});

  useEffect(() => {
    onClearSecretsChange?.(Object.keys(clearedSecrets));
  }, [clearedSecrets, onClearSecretsChange]);

  const secretClear: SecretClearApi = {
    isCleared: (key) => key in clearedSecrets,
    clear: (key, previous) =>
      setClearedSecrets((current) => ({ ...current, [key]: previous })),
    undo: (key) =>
      setClearedSecrets((current) => {
        if (!(key in current)) {
          return current;
        }

        const next = { ...current };
        delete next[key];
        return next;
      }),
  };

  return { clearedSecrets, setClearedSecrets, secretClear };
}
