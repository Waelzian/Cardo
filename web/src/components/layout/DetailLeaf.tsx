import type { ReactNode } from "react";
import { PivotMark } from "@/components/brand/PivotMark";
import { StatusMark, type MarkStatus } from "@/components/ui/StatusMark";

type Props = {
  recordLabel: string;
  title: string;
  subtitle?: string;
  status?: { status: MarkStatus; label?: string };
  children: ReactNode;
  footerLeft?: ReactNode;
  footerRight?: ReactNode;
};

/**
 * The signature detail leaf: a second surface that pivots off the rail-edge
 * hairline. Its content order stays record label, name, subtitle, status, body.
 */
export function DetailLeaf({
  recordLabel,
  title,
  subtitle,
  status,
  children,
  footerLeft,
  footerRight,
}: Props) {
  return (
    <aside className="leaf" aria-label={recordLabel}>
      <i className="leaf-hinge" aria-hidden="true" />
      <PivotMark size={16} className="leaf-pivot" />

      <p className="leaf-record">{recordLabel}</p>
      <h2>{title}</h2>
      {subtitle ? <p className="leaf-subtitle">{subtitle}</p> : null}
      {status ? <StatusMark status={status.status} label={status.label} /> : null}

      <div className="leaf-scroll">{children}</div>

      {footerLeft || footerRight ? (
        <footer className="leaf-foot">
          <span>{footerLeft}</span>
          <span className="tnum">{footerRight}</span>
        </footer>
      ) : null}
    </aside>
  );
}
