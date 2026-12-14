import { useQuery } from "@tanstack/react-query";
import { serversHostApi } from "@/panel/api";
import type { ServerServiceDetail } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { errorMessage } from "@/panel/api";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatBytes } from "../serverFormat";

/** systemd 单元详情：ActiveState/SubState、开机自启与主进程。 */
export function ServiceDetailDialog({ serverId, unit, onClose }: {
  serverId: string;
  unit: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const detail = useQuery<ServerServiceDetail>({
    queryKey: ["server-service-detail", serverId, unit],
    queryFn: () => serversHostApi.serviceDetail(serverId, unit),
  });

  return (
    <Modal
      title={`${t("servers.inventory.detailTitle")} · ${unit}`}
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {detail.isLoading ? <p className="servers-note">{t("common.loading")}</p>
        : detail.isError ? <p className="servers-note" role="alert">{errorMessage(detail.error)}</p>
          : detail.data ? (
            <dl className="f-meta">
              <Spec label={t("servers.inventory.description")} value={detail.data.description} />
              <Spec label={t("servers.inventory.activeState")} value={detail.data.activeState} />
              <Spec label={t("servers.inventory.subState")} value={detail.data.subState} />
              <Spec label={t("servers.inventory.unitFileState")} value={detail.data.unitFileState} />
              <Spec label={t("servers.inventory.mainPid")} value={String(detail.data.mainPid)} />
              <Spec label={t("servers.inventory.memory")} value={formatBytes(detail.data.memoryBytes)} />
              <Spec label={t("servers.inventory.fragment")} value={detail.data.fragmentPath} />
            </dl>
          ) : null}
    </Modal>
  );
}

function Spec({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd className="servers-mono">{value || "—"}</dd>
    </div>
  );
}
