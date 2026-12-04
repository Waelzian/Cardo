import { useQuery } from "@tanstack/react-query";
import { deploymentsApi, errorMessage } from "@/panel/api";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { ListSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
      footer={<Button onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        {check.isLoading ? <ListSkeleton label={t("common.loading")} rows={3} /> : null}
        {check.error ? (
          <p className="f-notice f-notice--danger" role="alert">{errorMessage(check.error)}</p>
        ) : null}

        {data ? (
          <>
            <dl className="f-meta">
              <div>
                <dt>{t("gateway.upgrade.storedVersion")}</dt>
                <dd>{data.storedVersion ?? "—"}</dd>
              </div>
              <div>
                <dt>{t("gateway.upgrade.liveVersion")}</dt>
                <dd>{data.liveVersion ?? "—"}</dd>
              </div>
              <div>
                <dt>{t("gateway.upgrade.verdict")}</dt>
                <dd>{t(`gateway.upgrade.verdict.${data.verdict}` as never)}</dd>
              </div>
              <div>
                <dt>{t("gateway.upgrade.checkedAt")}</dt>
                <dd>{new Date(data.checkedAt).toLocaleString()}</dd>
              </div>
            </dl>

            {data.warnings.length > 0 ? (
              <ul className="f-notice f-notice--danger">
                {data.warnings.map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            ) : null}

            <section className="f-dialog-section">
              <h3>{t("gateway.upgrade.pluginDiff")}</h3>
              <p className="f-field__hint">
                {t("gateway.upgrade.added")}: {data.addedHttpPlugins.join("、") || "—"}
              </p>
              <p className="f-field__hint">
                {t("gateway.upgrade.removed")}: {data.removedHttpPlugins.join("、") || "—"}
              </p>
              <p className="f-field__hint">
                {t("gateway.upgrade.addedStream")}: {data.addedStreamPlugins.join("、") || "—"}
              </p>
              <p className="f-field__hint">
                {t("gateway.upgrade.removedStream")}: {data.removedStreamPlugins.join("、") || "—"}
              </p>
              <p className="f-field__hint">
                {t("gateway.upgrade.streamChanged")}: {data.streamSupportedChanged ? t("common.yes") : t("common.no")}
                {" · "}
                {t("gateway.upgrade.catalogChanged")}: {data.catalogHashChanged ? t("common.yes") : t("common.no")}
              </p>
            </section>
          </>
        ) : null}
      </div>
    </Modal>
  );
}
