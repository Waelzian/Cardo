import type { SetupStatus } from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";

export function SetupDatabaseStep({
  status,
  tested,
  testError,
  testing,
  onTest,
  onNext,
}: {
  status?: SetupStatus;
  tested: { success: boolean; detail: string } | null;
  testError: string | null;
  testing: boolean;
  onTest: () => void;
  onNext: () => void;
}) {
  const { t } = useI18n();

  return (
    <div className="stack">
      <dl className="meta-grid">
        <div>
          <dt>{t("setup.stepDatabase")}</dt>
          <dd>
            {status?.databaseConnected
              ? t("setup.databaseReady")
              : (status?.error ?? t("setup.databaseFailed"))}
          </dd>
        </div>
        <div>
          <dt>{t("setup.databaseVersion")}</dt>
          <dd className="tnum">{status?.databaseVersion ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("setup.connectionTarget")}</dt>
          <dd className="mono">{status?.connectionTarget ?? "—"}</dd>
        </div>
      </dl>

      {tested ? (
        <div className={`notice${tested.success ? "" : " notice--error"}`}>
          {tested.success ? t("setup.databaseReady") : t("setup.databaseFailed")}
          {tested.detail ? ` · ${tested.detail}` : ""}
        </div>
      ) : null}
      {testError ? <div className="notice notice--error">{testError}</div> : null}

      <div className="row">
        <button type="button" className="btn" onClick={onTest} disabled={testing}>
          {testing ? t("setup.testing") : t("setup.testDatabase")}
        </button>
        <button
          type="button"
          className="btn btn-primary"
          onClick={onNext}
          disabled={!status?.databaseConnected && !tested?.success}
        >
          {t("common.next")}
        </button>
      </div>
    </div>
  );
}
