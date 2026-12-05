import { useMutation } from "@tanstack/react-query";
import { useNavigate } from "react-router-dom";
import { deploymentsApi, errorMessage } from "@/panel/api";
import type { BlocklistResult } from "@/panel/api/gateway";
import { useSession } from "@/panel/hooks/panelSession";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import type { RealtimeAttackEntry } from "./useRealtimeMapStream";

export function BlockIpDialog({
  attack,
  onClose,
}: {
  attack: RealtimeAttackEntry | null;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const navigate = useNavigate();
  const canPublish = hasPermission(user, "gateway.publish");

  const mutation = useMutation({
    mutationFn: () => {
      if (!attack?.dstGatewayId) {
        throw new Error(t("realtime.block.noGateway"));
      }

      return deploymentsApi.blockIp(attack.dstGatewayId, attack.srcIp);
    },
    onSuccess: (result: BlocklistResult) => {
      notify(
        "success",
        result.added ? t("realtime.block.saved") : t("realtime.block.already"),
      );
    },
    onError: (error) => {
      notify("error", `${t("realtime.block.error")} ${errorMessage(error)}`);
    },
  });

  if (!attack) {
    return null;
  }

  const result = mutation.data ?? null;
  const canBlock = Boolean(attack.dstGatewayId);

  const goPublish = () => {
    const params = new URLSearchParams();
    if (attack.dstEnvironmentId) {
      params.set("env", attack.dstEnvironmentId);
    }
    if (attack.dstGatewayId) {
      params.set("dep", attack.dstGatewayId);
    }
    onClose();
    navigate(`/gateway/releases?${params.toString()}`);
  };

  return (
    <Modal
      title={t("realtime.block.title")}
      description={t("realtime.block.body")}
      onClose={onClose}
      footer={
        result ? (
          <>
            {canPublish ? (
              <Button variant="quiet" onClick={goPublish}>{t("realtime.block.publish")}</Button>
            ) : null}
            <Button variant="primary" onClick={onClose}>{t("common.close")}</Button>
          </>
        ) : (
          <>
            <Button variant="quiet" onClick={onClose}>{t("realtime.block.cancel")}</Button>
            <Button
              variant="primary"
              onClick={() => mutation.mutate()}
              busy={mutation.isPending}
              disabled={!canBlock}
            >
              {t("realtime.block.confirm")}
            </Button>
          </>
        )
      }
    >
      <div className="rtm-block">
        <dl className="rtm-block__facts">
          <div>
            <dt>{t("realtime.block.ip")}</dt>
            <dd className="rtm-mono">{attack.srcIp}</dd>
          </div>
          <div>
            <dt>{t("realtime.block.gateway")}</dt>
            <dd>{attack.dstLabel}</dd>
          </div>
        </dl>

        <p className="rtm-block__scope">{t("realtime.block.scope")}</p>

        {!canBlock ? (
          <p className="rtm-block__warn" role="status">{t("realtime.block.noGateway")}</p>
        ) : null}

        {result ? (
          <div className="rtm-block__success" role="status">
            <strong>{t("realtime.block.saved")}</strong>
            <p>{t("realtime.block.savedHint")}</p>
            <p className="rtm-mono">
              {t("realtime.block.blacklistCount", { count: result.blacklistCount })}
            </p>
          </div>
        ) : null}
      </div>
    </Modal>
  );
}
