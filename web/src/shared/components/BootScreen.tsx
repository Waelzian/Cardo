import { FocusPortalShell } from "@/shared/components/focus/FocusTask";
import "./BootScreen.css";

export function BootScreen({ message }: { message?: string }) {
  return (
    <FocusPortalShell>
      <div className="focus-boot" role="status">
        <span className="focus-boot__spinner" aria-hidden="true" />
        <span>{message}</span>
      </div>
    </FocusPortalShell>
  );
}
