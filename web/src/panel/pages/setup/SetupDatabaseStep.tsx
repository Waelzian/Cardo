import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./setup.css";

export function SetupDatabaseStep({
  tested,
  testError,
  testing,
  onTest,
  onNext,
}: {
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
              {tested
                ? (tested.success ? t("setup.databaseReady") : t("setup.databaseFailed"))
                : t("setup.databaseUnknown")}
            </dd>
          </div>
          <div>
            <dt>{t("setup.databaseVersion")}</dt>
            <dd>{tested?.detail || "—"}</dd>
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
        <Button onClick={onNext} disabled={!tested?.success}>
          {t("common.next")}
        </Button>
      </div>
    </WorkspaceSection>
  );
}
