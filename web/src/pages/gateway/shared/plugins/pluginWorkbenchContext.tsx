import { createContext, useContext, type ReactNode } from "react";

/** 服务端字段错误：键为 `插件.字段路径`，值是第一条消息。 */
const FieldErrorContext = createContext<Record<string, string>>({});

export function PluginFieldErrorProvider({
  errors,
  children,
}: {
  errors: Record<string, string>;
  children: ReactNode;
}) {
  return <FieldErrorContext.Provider value={errors}>{children}</FieldErrorContext.Provider>;
}

export function usePluginFieldError(key: string): string | null {
  return useContext(FieldErrorContext)[key] ?? null;
}

/** 显式清除密钥：键为 `插件.字段`，值是清除前的原值，用于取消清除。 */
export type SecretClearApi = {
  isCleared: (key: string) => boolean;
  clear: (key: string, previous: unknown) => void;
  undo: (key: string) => void;
};

const SecretClearContext = createContext<SecretClearApi | null>(null);

export function PluginSecretClearProvider({
  value,
  children,
}: {
  value: SecretClearApi;
  children: ReactNode;
}) {
  return <SecretClearContext.Provider value={value}>{children}</SecretClearContext.Provider>;
}

export function useSecretClear(): SecretClearApi | null {
  return useContext(SecretClearContext);
}
