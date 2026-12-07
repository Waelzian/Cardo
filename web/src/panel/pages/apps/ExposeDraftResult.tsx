import { useNavigate } from "react-router-dom";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 暴露草稿创建结果：明确告知尚未上线，并提供发布中心入口。 */
export function ExposeDraftResult({ deploymentId, onClose }: {
  deploymentId: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const navigate = useNavigate();

  const goReleases = () => {
    onClose();
    navigate(`/gateway/releases?dep=${deploymentId}`);
  };

  return (
    <Modal
      title={t("apps.expose.draftTitle")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>
          <Button variant="primary" onClick={goReleases}>{t("apps.expose.goReleaseCenter")}</Button>
        </>
      }
    >
      <p className="f-notice" role="status">{t("apps.expose.draftHint")}</p>
    </Modal>
  );
}
