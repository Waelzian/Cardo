import { Route } from "lucide-react";
import { useState } from "react";
import { DeploymentScopeFields } from "@/panel/components/shell/DeploymentScopeSelect";
import { LanguageToggle } from "@/shared/components/LanguageToggle";
import { ShellFrame } from "@/panel/components/shell/ShellFrame";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ControlsPreview } from "./ControlsPreview";
import { PortalPreview } from "./PortalPreview";
import { WorkspacePreview } from "./WorkspacePreview";
import { previewCopy } from "./copy";
import "./DesignPreview.css";

type Mode = "panel" | "portal" | "controls";

export function DesignPreview() {
  const { lang, t } = useI18n();
  const copy = previewCopy[lang];
  const [mode, setMode] = useState<Mode>("panel");
  const [envId, setEnvId] = useState("demo");
  const [depId, setDepId] = useState("internal");
  const environments = [{ id: "demo", name: copy.environment }, { id: "staging", name: copy.staging }];
  const deployments = envId === "demo"
    ? [{ id: "internal", name: copy.deployment }, { id: "backup", name: copy.secondaryDeployment }]
    : [{ id: "backup", name: copy.secondaryDeployment }];
  const labels = { panel: copy.panelView, portal: copy.portalView, controls: copy.controlsView };

  function changeEnvironment(id: string) {
    setEnvId(id);
    setDepId(id === "demo" ? "internal" : "backup");
  }

  return (
    <div className="focus-theme design-preview">
      <div className="preview-banner">
        <div className="preview-banner-title"><strong>{copy.preview}</strong><span>{copy.data}</span></div>
        <div className="preview-modes" role="group" aria-label={copy.previewViews}>
          {(["panel", "portal", "controls"] as const).map((key) => (
            <Button key={key} size="small" variant="quiet" aria-pressed={mode === key} onClick={() => setMode(key)}>
              {labels[key]}
            </Button>
          ))}
        </div>
      </div>
      {mode === "portal" ? <PortalPreview copy={copy} /> : (
        <ShellFrame
          renderNavigation={({ compact, close }) => (
            <nav className={`preview-navigation${compact ? " is-compact" : ""}`} aria-label={t("nav.primary")}>
              {!compact && <p>{copy.gateway}</p>}
              <Button size="small" variant="quiet" aria-current={mode === "panel" ? "page" : undefined} aria-label={copy.routes}
                onClick={() => { setMode("panel"); close(); }}>
                <Route size={17} aria-hidden="true" />{!compact && copy.routes}
              </Button>
            </nav>
          )}
          toolbar={<>
            <div className="shell-crumb">{mode === "panel" ? `${copy.gateway} / ${copy.routes}` : copy.controlsView}</div>
            {mode === "panel" && (
              <div className="shell-toolbar-context">
                <DeploymentScopeFields environments={environments} deployments={deployments} envId={envId} depId={depId}
                  onEnvironmentChange={changeEnvironment} onDeploymentChange={setDepId} />
              </div>
            )}
            <LanguageToggle />
          </>}
        >
          {mode === "panel" ? <WorkspacePreview copy={copy} /> : <ControlsPreview copy={copy} />}
        </ShellFrame>
      )}
    </div>
  );
}
