import { useQuery } from "@tanstack/react-query";
import { deploymentsApi, errorMessage } from "@/api";
import { Modal } from "@/components/ui/Modal";
import { useI18n } from "@/i18n/I18nProvider";

/** 升级检查：实时探测与存档能力档案对比，只读，不落库。 */
export function UpgradeCheckDialog({
  deploymentId,
  onClose,
}: {
  deploymentId: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const check = useQuery({
    queryKey: ["gateway-upgrade-check", deploymentId],
    queryFn: () => deploymentsApi.upgradeCheck(deploymentId),
    retry: false,
  });

  const data = check.data;

  return (
    <Modal
      title={t("gateway.upgrade.title")}
      description={t("gateway.upgrade.hint")}
      onClose={onClose}
      wide
      footer={
        <button type="button" className="btn btn-primary" onClick={onClose}>
          {t("common.close")}
        </button>
      }
    >
      {check.isLoading ? <p className="hint">{t("common.loading")}</p> : null}
      {check.error ? <p className="notice notice--error">{errorMessage(check.error)}</p> : null}

      {data ? (
        <>
          <dl className="leaf-meta">
            <div>
              <dt>{t("gateway.upgrade.storedVersion")}</dt>
              <dd className="tnum">{data.storedVersion ?? "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.upgrade.liveVersion")}</dt>
              <dd className="tnum">{data.liveVersion ?? "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.upgrade.verdict")}</dt>
              <dd>{t(`gateway.upgrade.verdict.${data.verdict}` as never)}</dd>
            </div>
            <div>
              <dt>{t("gateway.upgrade.checkedAt")}</dt>
              <dd className="tnum">{new Date(data.checkedAt).toLocaleString()}</dd>
            </div>
          </dl>

          {data.warnings.length > 0 ? (
            <ul className="notice notice--error">
              {data.warnings.map((warning) => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          ) : null}

          <h3>{t("gateway.upgrade.pluginDiff")}</h3>
          <p className="tnum">
            {t("gateway.upgrade.added")}: {data.addedHttpPlugins.join("、") || "—"}
          </p>
          <p className="tnum">
            {t("gateway.upgrade.removed")}: {data.removedHttpPlugins.join("、") || "—"}
          </p>
          <p className="tnum">
            {t("gateway.upgrade.addedStream")}: {data.addedStreamPlugins.join("、") || "—"}
          </p>
          <p className="tnum">
            {t("gateway.upgrade.removedStream")}: {data.removedStreamPlugins.join("、") || "—"}
          </p>
          <p className="hint">
            {t("gateway.upgrade.streamChanged")}: {data.streamSupportedChanged ? t("common.yes") : t("common.no")}
            {" · "}
            {t("gateway.upgrade.catalogChanged")}: {data.catalogHashChanged ? t("common.yes") : t("common.no")}
          </p>
        </>
      ) : null}
    </Modal>
  );
}
