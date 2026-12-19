import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { GatewayExposureResult } from "@/shared/api/types";
import "../servers/containers/containers.css";

/** 一键暴露结果：明确区分已提交发布与仅创建草稿。 */
export function ExposeGatewayResult({ result, onClose, onOpenRoute }: {
  result: GatewayExposureResult;
  onClose: () => void;
  onOpenRoute: () => void;
}) {
  const { t } = useI18n();

  return (
    <Modal
      title={result.published ? t("expose.doneTitle") : t("expose.draftTitle")}
      onClose={onClose}
      footer={(
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>
          <Button variant="primary" onClick={onOpenRoute}>{t("expose.openRoute")}</Button>
        </>
      )}
    >
      <div className="f-stack">
        <p className="f-notice" role="status">
          {result.published ? t("expose.doneHint") : t("expose.draftHint")}
        </p>
        <dl className="expose-result">
          <dt>{t("expose.accessUrl")}</dt><dd className="servers-mono">{result.accessUrl}</dd>
          <dt>{t("expose.upstream")}</dt><dd className="servers-mono">{result.upstreamHost}:{result.targetPort}</dd>
        </dl>
        {result.publishWarning ? <p className="f-form-error" role="alert">{result.publishWarning}</p> : null}
      </div>
    </Modal>
  );
}
