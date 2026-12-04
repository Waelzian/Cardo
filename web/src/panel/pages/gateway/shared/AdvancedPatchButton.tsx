import { useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ResourcePatchDialog } from "./ResourcePatchDialog";

/** 受管对象详情里的「高级字段」入口；只打开对话框，不预取数据。 */
export function AdvancedPatchButton({ deploymentId, kind, resourceId }: {
  deploymentId: string;
  kind: string;
  resourceId: string;
}) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);

  return (
    <>
      <Button size="small" variant="quiet" onClick={() => setOpen(true)}>
        {t("gateway.patch.button")}
      </Button>
      {open ? (
        <ResourcePatchDialog
          deploymentId={deploymentId}
          kind={kind}
          resourceId={resourceId}
          onClose={() => setOpen(false)}
        />
      ) : null}
    </>
  );
}
