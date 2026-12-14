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

export function WorkspaceSection({ title, description, actions, className, children }: {
  title: string;
  description?: ReactNode;
  /** 放在分区标题同一行右侧的操作。 */
  actions?: ReactNode;
  className?: string;
  children: ReactNode;
}) {
  const id = useId();
  const heading = <h2 id={id}>{title}</h2>;

  return (
    <section className={className ? `f-workspace-section ${className}` : "f-workspace-section"} aria-labelledby={id}>
      {actions
        ? <div className="f-workspace-section__head">{heading}<div className="f-workspace-actions">{actions}</div></div>
        : heading}
      {description && <p className="f-workspace-section__description">{description}</p>}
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
