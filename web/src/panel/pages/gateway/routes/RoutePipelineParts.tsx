import type { ReactNode } from "react";

export function MetaRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="routes-pipeline-row">
      <dt>{label}</dt>
      <dd>{children}</dd>
    </div>
  );
}

export function StageHeader({ step, title, kicker }: { step: string; title: string; kicker: string }) {
  return (
    <header className="routes-pipeline-stage__head">
      <span className="routes-pipeline-stage__step">{step}</span>
      <div>
        <h3>{title}</h3>
        <p>{kicker}</p>
      </div>
    </header>
  );
}
