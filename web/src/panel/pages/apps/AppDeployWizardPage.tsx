import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { Link, useParams } from "react-router-dom";
import { appsApi } from "@/panel/api";
import type { AppPackageDetail } from "@/shared/api/types";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useDeployWizard } from "./wizard/useDeployWizard";
import { ConfigPanel, PlacementPanel, ReviewPanel, VersionPanel } from "./wizard/WizardPanels";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

const STEPS = [
  "apps.wizard.step.version",
  "apps.wizard.step.config",
  "apps.wizard.step.placement",
  "apps.wizard.step.review",
] as const;

export function AppDeployWizardPage() {
  const { id } = useParams();
  const detail = useQuery({
    queryKey: ["app-package", id],
    queryFn: () => appsApi.packages.get(id!),
    enabled: Boolean(id),
  });

  if (detail.isLoading) return <div className="identity-workspace"><DetailSkeleton label="…" /></div>;
  if (!detail.data) return null;

  return <DeployWizard detail={detail.data} />;
}

function DeployWizard({ detail }: { detail: AppPackageDetail }) {
  const { t } = useI18n();
  const wizard = useDeployWizard(detail);
  const panel = wizard.step === 0
    ? <VersionPanel wizard={wizard} />
    : wizard.step === 1
      ? <ConfigPanel wizard={wizard} />
      : wizard.step === 2
        ? <PlacementPanel wizard={wizard} />
        : <ReviewPanel wizard={wizard} />;

  return (
    <div className="identity-workspace apps-workspace">
      <Link className="apps-back" to={`/apps/packages/${detail.summary.id}`}>
        <ArrowLeft size={16} aria-hidden="true" /> {t("apps.detail.back")}
      </Link>
      <header className="f-workspace-heading">
        <div>
          <h1>{t("apps.wizard.title")} · {detail.summary.name}</h1>
          <p>{t("apps.subtitle")}</p>
        </div>
      </header>

      <ol className="apps-steps" aria-label={t("apps.wizard.title")}>
        {STEPS.map((step, index) => (
          <li key={step} aria-current={index === wizard.step ? "step" : undefined}>
            <span className="mono">{String(index + 1).padStart(2, "0")}</span>
            <span>{t(step)}</span>
          </li>
        ))}
      </ol>

      <section className="apps-wizard-panel" aria-live="polite">
        {panel}
      </section>

      {wizard.error && <p className="apps-notice apps-notice--error" role="alert">{wizard.error}</p>}

      <footer className="f-workspace-footer">
        <div />
        <div className="f-workspace-actions">
          <Button variant="quiet" onClick={wizard.back} disabled={wizard.step === 0}>
            {t("apps.wizard.back")}
          </Button>
          {wizard.step < 3 ? (
            <Button variant="primary" onClick={wizard.next}>{t("apps.wizard.next")}</Button>
          ) : (
            <Button variant="primary" busy={wizard.isSubmitting} onClick={wizard.submit}>
              {t("apps.wizard.deploy")}
            </Button>
          )}
        </div>
      </footer>
    </div>
  );
}
