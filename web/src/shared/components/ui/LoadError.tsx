import type { ReactNode } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "./Button";
import "./FocusControls.css";

/** 加载失败的错误板：说明原因并提供重试，代替一片空白画布。 */
export function LoadError({ title, message, onRetry }: {
  title: ReactNode;
  message?: ReactNode;
  onRetry?: () => void;
}) {
  const { t } = useI18n();

  return (
    <div className="f-load-error" role="alert">
      <h2>{title}</h2>
      {message != null && <p>{message}</p>}
      {onRetry ? <Button size="small" onClick={onRetry}>{t("common.retry")}</Button> : null}
    </div>
  );
}
