import { useId, type ReactNode } from "react";
import "./FocusWorkspace.css";

export function WorkspaceHeading({ title, description, status, actions }: {
  title: string;
  description?: ReactNode;
  status?: ReactNode;
  actions?: ReactNode;
}) {
  return (
    <header className="f-workspace-heading">
      <div>
        <h1>{title}</h1>
        {description && <p>{description}</p>}
      </div>
      {(status || actions) && <div className="f-workspace-actions">{status}{actions}</div>}
    </header>
  );
}

export function WorkspaceSection({ title, description, children }: {
  title: string;
  description?: ReactNode;
  children: ReactNode;
}) {
  const id = useId();
  return (
    <section className="f-workspace-section" aria-labelledby={id}>
      <h2 id={id}>{title}</h2>
      {description && <p>{description}</p>}
      {children}
    </section>
  );
}

export function WorkspaceFields({ children }: { children: ReactNode }) {
  return <div className="f-workspace-fields">{children}</div>;
}

export function WorkspaceFooter({ children, actions }: { children?: ReactNode; actions: ReactNode }) {
  return (
    <footer className="f-workspace-footer">
      {children && <div>{children}</div>}
      <div className="f-workspace-actions">{actions}</div>
    </footer>
  );
}
