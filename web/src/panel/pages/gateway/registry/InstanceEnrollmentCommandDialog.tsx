import { useQuery } from "@tanstack/react-query";
import { errorMessage, instancesApi } from "@/panel/api";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 生成绑定实例的一次性入网命令；关闭后缓存清空，下次重新生成 token。 */
export function InstanceEnrollmentCommandDialog({
  instanceId,
  onClose,
}: {
  instanceId: string;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();

  const command = useQuery({
    queryKey: ["gateway-instance-enrollment", instanceId],
    queryFn: () => instancesApi.enrollmentCommand(instanceId),
    retry: false,
    staleTime: 0,
    gcTime: 0,
  });

  return (
    <Modal
      title={t("gateway.instances.enrollmentCommandTitle")}
      onClose={onClose}
      footer={<Button variant="secondary" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.instances.enrollmentCommandHint")}</p>

        {command.isError ? (
          <p className="f-notice f-notice--danger" role="alert">{errorMessage(command.error)}</p>
        ) : null}

        {command.data ? (
          <>
            <pre className="f-code-block">{command.data.command}</pre>
            <p className="f-field__hint">
              {t("gateway.instances.enrollmentExpires")}:{" "}
              {new Date(command.data.expiresAt).toLocaleString(lang)}
            </p>
          </>
        ) : command.isLoading ? (
          <p className="f-muted">{t("common.loading")}</p>
        ) : null}
      </div>
    </Modal>
  );
}
