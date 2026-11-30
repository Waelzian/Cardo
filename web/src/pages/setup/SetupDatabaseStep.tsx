import type { SetupStatus } from "@/api/types";
import { WorkspaceSection } from "@/components/layout/FocusWorkspace";
import { Button } from "@/components/ui/Button";
import { useI18n } from "@/i18n/I18nProvider";
import "./setup.css";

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
    <WorkspaceSection title={t("setup.stepDatabase")}>
      <div className="f-stack">
        <dl className="f-meta">
          <div>
            <dt>{t("common.status")}</dt>
            <dd>
              {status?.databaseConnected
                ? t("setup.databaseReady")
                : (status?.error ?? t("setup.databaseFailed"))}
            </dd>
          </div>
          <div>
            <dt>{t("setup.databaseVersion")}</dt>
            <dd>{status?.databaseVersion ?? "—"}</dd>
          </div>
          <div>
            <dt>{t("setup.connectionTarget")}</dt>
            <dd>{status?.connectionTarget ?? "—"}</dd>
          </div>
        </dl>

        {tested ? (
          <p
            className={`f-notice${tested.success ? "" : " f-notice--danger"}`}
            role={tested.success ? "status" : "alert"}
          >
            {tested.success ? t("setup.databaseReady") : t("setup.databaseFailed")}
            {tested.detail ? ` · ${tested.detail}` : ""}
          </p>
        ) : null}
        {testError ? <p className="f-form-error" role="alert">{testError}</p> : null}
      </div>

      <div className="setup-actions">
        <Button variant="secondary" busy={testing} onClick={onTest}>
          {t("setup.testDatabase")}
        </Button>
        <Button onClick={onNext} disabled={!status?.databaseConnected && !tested?.success}>
          {t("common.next")}
        </Button>
      </div>
    </WorkspaceSection>
  );
}
