import { FocusPortalShell } from "@/shared/components/focus/FocusTask";
import { PivotMark } from "@/shared/components/brand/PivotMark";
import "./BootScreen.css";

export function BootScreen({ message }: { message?: string }) {
  return (
    <FocusPortalShell>
      <div className="focus-boot" role="status">
        {/* 枢：品牌标记绕着销钉转动，代替通用的圆环。 */}
        <span className="focus-boot__mark" aria-hidden="true">
          <PivotMark size={22} />
        </span>
        <span>{message}</span>
      </div>
    </FocusPortalShell>
  );
}
